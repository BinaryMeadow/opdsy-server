using System.Text;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Library.Publications;

namespace Opdsy.Server.Library.Scanning;

/// <summary>
/// Reattaches a book that came back under a new path with different content (an edited or re-downloaded copy)
/// to the publication it replaced, so its id, urn:uuid, file id and per-user state survive the re-import.
/// </summary>
public sealed class PublicationReconciler(BookExtractor extractor, PublicationWriter writer)
{
    private const int MinimumIdentifierLength = 6;

    public async Task<IReadOnlyList<string>> ReconcileAsync(OpdsyDbContext db, DateTimeOffset addedSince, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var olds = await CandidatesAsync(db, db.Publications.Where(p => p.Files.All(f => f.IsMissing)), cancellationToken);
        if (olds.Count == 0)
        {
            return [];
        }

        var recent = (await db.Publications.AsNoTracking()
                .Where(p => p.MetadataOverride == null && p.Files.Count == 1 && p.Files.All(f => !f.IsMissing))
                .Select(p => new { p.Id, p.Added })
                .ToListAsync(cancellationToken))
            .Where(p => p.Added >= addedSince)
            .Select(p => p.Id)
            .ToList();
        var news = await CandidatesAsync(db, db.Publications.Where(p => recent.Contains(p.Id)), cancellationToken);
        var oldKeys = olds.Select(o => (Candidate: o, Key: MatchKey.From(o))).ToList();
        var matches = new List<(Candidate Old, Candidate New)>();
        foreach (var candidate in news)
        {
            var key = MatchKey.From(candidate);
            var found = oldKeys.Where(o => o.Candidate.Id != candidate.Id && key.Matches(o.Key)).Select(o => o.Candidate).ToList();
            if (found.Count == 1)
            {
                matches.Add((found[0], candidate));
            }
        }

        var replaced = new List<string>();
        foreach (var (old, current) in matches.GroupBy(m => m.Old.Id).Where(g => g.Count() == 1).Select(g => g.Single()))
        {
            if (await MergeAsync(db, old.Id, current.Id, cancellationToken))
            {
                replaced.Add(current.Identifier);
            }
        }

        return replaced;
    }

    private static async Task<List<Candidate>> CandidatesAsync(OpdsyDbContext db, IQueryable<Publication> query, CancellationToken cancellationToken)
    {
        var publications = await query.AsNoTracking().Select(p => new { p.Id, p.Identifier, p.ExtractedMetadata }).ToListAsync(cancellationToken);
        if (publications.Count == 0)
        {
            return [];
        }

        var ids = publications.Select(p => p.Id).ToList();
        var mediaTypes = (await db.LibraryFiles.AsNoTracking()
                .Where(f => f.PublicationId != null && ids.Contains(f.PublicationId.Value))
                .Select(f => new { PublicationId = f.PublicationId!.Value, f.MediaType })
                .ToListAsync(cancellationToken))
            .ToLookup(f => f.PublicationId, f => f.MediaType);
        return [.. publications.Select(p => new Candidate(p.Id, p.Identifier, p.ExtractedMetadata, [.. mediaTypes[p.Id].Distinct(StringComparer.Ordinal)]))];
    }

    private async Task<bool> MergeAsync(OpdsyDbContext db, int oldId, int newId, CancellationToken cancellationToken)
    {
        var file = await db.LibraryFiles.Include(f => f.Library).SingleAsync(f => f.PublicationId == newId, cancellationToken);
        if (file.Library is not { IsOffline: false } library
            || AudiobookGrouper.IsGroupedTrack(file.RelativePath) || AudiobookGrouper.IsPart(file.RelativePath)
            || !new PathGuard(library.RootPath).TryResolve(file.RelativePath, out var fullPath))
        {
            return false;
        }

        var extracted = await extractor.ExtractAsync(fullPath, file.RelativePath, cancellationToken);
        if (extracted is null || extracted.Failed)
        {
            return false;
        }

        var old = await db.Publications.SingleAsync(p => p.Id == oldId, cancellationToken);
        var previous = (await db.LibraryFiles
                .Where(f => f.PublicationId == oldId && f.IsMissing && f.MediaType == file.MediaType)
                .ToListAsync(cancellationToken))
            .MaxBy(f => f.MissingSince);
        if (previous is null)
        {
            file.PublicationId = oldId;
            file.Publication = old;
        }
        else
        {
            await ReuseFileRecordAsync(db, previous, file, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await MoveUserStateAsync(db, oldId, newId, cancellationToken);
        await writer.WriteAsync(db, old, extracted.Metadata, extracted.Cover, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await db.Publications.Where(p => p.Id == newId).ExecuteDeleteAsync(cancellationToken);
        return true;
    }

    private static async Task ReuseFileRecordAsync(OpdsyDbContext db, LibraryFile previous, LibraryFile file, CancellationToken cancellationToken)
    {
        db.LibraryFiles.Remove(file);
        await db.SaveChangesAsync(cancellationToken);
        await db.PageIndexes.Where(p => p.LibraryFileId == previous.Id).ExecuteDeleteAsync(cancellationToken);
        previous.LibraryId = file.LibraryId;
        previous.RelativePath = file.RelativePath;
        previous.MediaType = file.MediaType;
        previous.Length = file.Length;
        previous.LastModified = file.LastModified;
        previous.ContentHash = file.ContentHash;
        previous.IsMissing = false;
        previous.MissingSince = null;
        previous.LastSeenScanId = file.LastSeenScanId;
        previous.ExtractionVersion = file.ExtractionVersion;
        previous.ScanError = file.ScanError;
        previous.Position = file.Position;
        previous.Duration = file.Duration;
        previous.Bitrate = file.Bitrate;
        previous.TrackTitle = file.TrackTitle;
        previous.Crc32 = file.Crc32;
        previous.HasUndecodablePages = file.HasUndecodablePages;
        previous.FolderPath = file.FolderPath;
    }

    private static async Task MoveUserStateAsync(OpdsyDbContext db, int oldId, int newId, CancellationToken cancellationToken)
    {
        var progress = db.ReadingProgress;
        await progress.Where(o => o.PublicationId == oldId && progress.Any(n => n.PublicationId == newId && n.UserId == o.UserId && n.Modified > o.Modified))
            .ExecuteDeleteAsync(cancellationToken);
        await progress.Where(n => n.PublicationId == newId && progress.Any(o => o.PublicationId == oldId && o.UserId == n.UserId))
            .ExecuteDeleteAsync(cancellationToken);
        await progress.Where(n => n.PublicationId == newId).ExecuteUpdateAsync(s => s.SetProperty(p => p.PublicationId, oldId), cancellationToken);

        var favourites = db.Favourites;
        await favourites.Where(n => n.PublicationId == newId && favourites.Any(o => o.PublicationId == oldId && o.UserId == n.UserId))
            .ExecuteDeleteAsync(cancellationToken);
        await favourites.Where(n => n.PublicationId == newId).ExecuteUpdateAsync(s => s.SetProperty(f => f.PublicationId, oldId), cancellationToken);

        await db.Annotations.Where(a => a.PublicationId == newId).ExecuteUpdateAsync(s => s.SetProperty(a => a.PublicationId, oldId), cancellationToken);

        var items = db.CollectionItems;
        await items.Where(n => n.PublicationId == newId && items.Any(o => o.PublicationId == oldId && o.CollectionId == n.CollectionId))
            .ExecuteDeleteAsync(cancellationToken);
        await items.Where(n => n.PublicationId == newId).ExecuteUpdateAsync(s => s.SetProperty(i => i.PublicationId, oldId), cancellationToken);
    }

    private sealed record Candidate(int Id, string Identifier, string? Metadata, List<string> MediaTypes);

    private sealed record MatchKey(HashSet<string> Identifiers, string Title, string Author, List<string> MediaTypes)
    {
        public static MatchKey From(Candidate candidate)
        {
            var metadata = LibraryJsonContext.ReadMetadata(candidate.Metadata);
            var identifiers = metadata.Identifiers.Select(i => NormaliseIdentifier(i.Value))
                .Where(i => i.Length >= MinimumIdentifierLength)
                .ToHashSet(StringComparer.Ordinal);
            return new MatchKey(identifiers, Normalise(metadata.Title), NormaliseName(metadata.GetAuthors().FirstOrDefault()?.Name), candidate.MediaTypes);
        }

        public bool Matches(MatchKey old)
        {
            var title = Title.Length > 0 && Title == old.Title;
            var author = Author.Length > 0 && Author == old.Author;
            if (Identifiers.Count > 0 && old.Identifiers.Count > 0)
            {
                return Identifiers.Overlaps(old.Identifiers) && (title || author);
            }

            return title && author && MediaTypes.Count == 1 && old.MediaTypes.Contains(MediaTypes[0], StringComparer.Ordinal);
        }

        private static string NormaliseIdentifier(string value)
        {
            var text = value.Trim().ToLowerInvariant();
            foreach (var prefix in (string[])["urn:uuid:", "urn:isbn:", "isbn:", "uuid:"])
            {
                if (text.StartsWith(prefix, StringComparison.Ordinal))
                {
                    text = text[prefix.Length..];
                    break;
                }
            }

            return text.Replace("-", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        }

        private static string NormaliseName(string? value) =>
            string.Join(' ', Normalise(value).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));

        private static string Normalise(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var builder = new StringBuilder(value.Length);
            foreach (var c in value.Normalize(NormalizationForm.FormKC).ToLowerInvariant())
            {
                builder.Append(char.IsLetterOrDigit(c) ? c : ' ');
            }

            return string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
