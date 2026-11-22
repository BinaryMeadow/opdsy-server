using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Metadata;
using Opdsy.Server.Metadata.Audio;

namespace Opdsy.Server.Library.Scanning;

public sealed partial class AudiobookGrouper(BookExtractor extractor, PublicationWriter writer, FormatLimits limits, ILogger<AudiobookGrouper> logger)
{
    public static bool IsGroupedTrack(string relativePath) => AudioBookReader.IsGroupedTrack(relativePath);

    public static bool IsPart(string relativePath) => AudiobookParts.IsPart(relativePath);

    public static string DirectoryOf(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        var index = relativePath.LastIndexOf('/');
        return index < 0 ? "" : relativePath[..index];
    }

    public async Task AssembleAsync(OpdsyDbContext db, LibraryRoot root, string directory, AudiobookContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(context);

        var files = await FilesInAsync(db, root.Id, directory, IsGroupedTrack, cancellationToken);
        if (files.Count == 0)
        {
            return;
        }

        var tracks = new List<AudiobookTrack>();
        var byPath = files.ToDictionary(f => f.RelativePath, StringComparer.Ordinal);
        foreach (var (file, index) in files.Select((f, i) => (f, i)))
        {
            tracks.Add(new AudiobookTrack(file.RelativePath, index < limits.MaxAudiobookTracks ? await ReadAsync(root, file, context, cancellationToken) : null));
        }

        if (files.Count > limits.MaxAudiobookTracks)
        {
            LogTooManyTracks(directory, files.Count, limits.MaxAudiobookTracks);
        }

        var ordered = AudiobookAssembler.Order(tracks);
        var combined = AudiobookAssembler.Combine(ordered, FallbackTitle(directory, files));
        var owner = await OwnerAsync(db, root.Id, directory, files, cancellationToken);
        var publication = await writer.WriteAsync(db, owner, combined.Metadata, combined.Cover, cancellationToken);
        for (var i = 0; i < ordered.Count; i++)
        {
            var file = byPath[ordered[i].RelativePath];
            file.Publication = publication;
            file.Position = i;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task AssemblePartsAsync(OpdsyDbContext db, LibraryRoot root, string directory, AudiobookContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(context);

        var files = await FilesInAsync(db, root.Id, directory, IsPart, cancellationToken);
        if (files.Count > limits.MaxAudiobookTracks)
        {
            LogTooManyTracks(directory, files.Count, limits.MaxAudiobookTracks);
            files = files.Where(f => context.Triggered.Contains(f.RelativePath)).ToList();
        }

        var extracted = new Dictionary<string, ExtractedBook?>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            extracted[file.RelativePath] = await ExtractAsync(root, file, context, cancellationToken);
        }

        var byPath = files.ToDictionary(f => f.RelativePath, StringComparer.Ordinal);
        var tracks = files.Select(f => new AudiobookTrack(f.RelativePath, Readable(extracted[f.RelativePath])));
        var claimed = new HashSet<Publication>(ReferenceEqualityComparer.Instance);
        foreach (var book in AudiobookParts.Partition(tracks).OrderBy(b => b.Count == 1))
        {
            var members = book.Select(t => byPath[t.RelativePath]).ToList();
            var publication = book.Count == 1
                ? await StandaloneAsync(db, members[0], extracted[members[0].RelativePath], claimed, context, cancellationToken)
                : await CombineAsync(db, members, book, claimed, cancellationToken);
            if (publication is not null)
            {
                claimed.Add(publication);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<Publication?> StandaloneAsync(OpdsyDbContext db, LibraryFile file, ExtractedBook? extracted, HashSet<Publication> claimed, AudiobookContext context, CancellationToken cancellationToken)
    {
        var current = file.Publication;
        var taken = current is not null && claimed.Contains(current);
        var shared = current is not null && !taken && current.Id != 0
            && await db.LibraryFiles.AnyAsync(f => f.PublicationId == current.Id && f.Id != file.Id, cancellationToken);
        if (extracted is null || (current is not null && !taken && !shared && !context.Triggered.Contains(file.RelativePath)))
        {
            return current;
        }

        file.Position = 0;
        file.Publication = await writer.WriteAsync(db, taken ? null : current, extracted.Metadata, extracted.Cover, cancellationToken);
        return file.Publication;
    }

    private async Task<Publication> CombineAsync(OpdsyDbContext db, List<LibraryFile> members, IReadOnlyList<AudiobookTrack> book, HashSet<Publication> claimed, CancellationToken cancellationToken)
    {
        var combined = AudiobookAssembler.Combine(book, Path.GetFileNameWithoutExtension(members[0].RelativePath));
        var owner = members.Select(m => m.Publication)
            .OfType<Publication>()
            .Where(p => !claimed.Contains(p))
            .GroupBy(p => p)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key.Id)
            .Select(g => g.Key)
            .FirstOrDefault();
        var publication = await writer.WriteAsync(db, owner, combined.Metadata, combined.Cover, cancellationToken);
        for (var i = 0; i < members.Count; i++)
        {
            members[i].Publication = publication;
            members[i].Position = i;
        }

        return publication;
    }

    private static BookReadResult? Readable(ExtractedBook? extracted) =>
        extracted is null || extracted.Failed ? null : new BookReadResult(extracted.Metadata, extracted.Cover);

    private static string FallbackTitle(string directory, List<LibraryFile> files) =>
        directory.Length > 0 ? Path.GetFileName(directory) : files.Count == 1 ? Path.GetFileNameWithoutExtension(files[0].RelativePath) : "Audiobook";

    private static async Task<List<LibraryFile>> FilesInAsync(OpdsyDbContext db, int libraryId, string directory, Func<string, bool> include, CancellationToken cancellationToken)
    {
        var query = db.LibraryFiles.Include(f => f.Publication).Where(f => f.LibraryId == libraryId && !f.IsMissing);
        query = directory.Length == 0
            ? query.Where(f => !f.RelativePath.Contains('/'))
            : query.Where(f => f.RelativePath.StartsWith(directory + "/"));
        var files = await query.ToListAsync(cancellationToken);
        return [.. files
            .Where(f => DirectoryOf(f.RelativePath) == directory && include(f.RelativePath))
            .OrderBy(f => Path.GetFileName(f.RelativePath), NaturalSortComparer.Instance)];
    }

    private async Task<BookReadResult?> ReadAsync(LibraryRoot root, LibraryFile file, AudiobookContext context, CancellationToken cancellationToken) =>
        Readable(await ExtractAsync(root, file, context, cancellationToken));

    private async Task<ExtractedBook?> ExtractAsync(LibraryRoot root, LibraryFile file, AudiobookContext context, CancellationToken cancellationToken)
    {
        var extracted = await extractor.ExtractAsync(root.FullPath(file.RelativePath), file.RelativePath, cancellationToken);
        if (extracted is not null)
        {
            PublicationWriter.RecordOutcome(file, extracted, context.Scan, context.Counters, context.Triggered.Contains(file.RelativePath));
        }

        return extracted;
    }

    private static async Task<Publication?> OwnerAsync(OpdsyDbContext db, int libraryId, string directory, List<LibraryFile> files, CancellationToken cancellationToken)
    {
        var candidates = files.Where(f => f.Publication is not null)
            .GroupBy(f => f.Publication!)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key.Id)
            .Select(g => g.Key);
        foreach (var candidate in candidates)
        {
            var paths = await db.LibraryFiles.AsNoTracking()
                .Where(f => f.PublicationId == candidate.Id && !f.IsMissing)
                .Select(f => new { f.LibraryId, f.RelativePath })
                .ToListAsync(cancellationToken);
            var owner = paths
                .GroupBy(p => (p.LibraryId, Directory: DirectoryOf(p.RelativePath)))
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key.LibraryId)
                .ThenBy(g => g.Key.Directory, StringComparer.Ordinal)
                .Select(g => g.Key)
                .FirstOrDefault();
            if (owner.LibraryId == libraryId && owner.Directory == directory)
            {
                return candidate;
            }
        }

        return null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Audiobook directory {Directory} has {Count} tracks; only the first {Limit} were read")]
    private partial void LogTooManyTracks(string directory, int count, int limit);
}

public sealed record AudiobookContext(LibraryScan Scan, ScanCounters Counters, IReadOnlySet<string> Triggered);
