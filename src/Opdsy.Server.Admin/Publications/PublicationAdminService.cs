using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Admin.OnlineMetadata;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Covers;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Admin.Publications;

public sealed class PublicationAdminService(OpdsyDbContext db, MetadataOverrideService metadata, CoverStore covers)
{
    public const int MaxTake = 200;

    public async Task<PagedResult<PublicationListItem>> ListAsync(PublicationListQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (skip, take) = Window(request.Skip, request.Take);
        var query = request.Query;
        var publications = db.Publications.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query))
        {
            var pattern = "%" + query.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            publications = publications.Where(p => EF.Functions.Like(p.Title, pattern, "\\")
                || p.Contributors.Any(c => EF.Functions.Like(c.Contributor!.Name, pattern, "\\")));
        }

        if (request.LibraryId is { } library)
        {
            publications = publications.Where(p => p.Files.Any(f => f.LibraryId == library));
        }

        publications = FilterByStatus(publications, request.Status);
        var total = await publications.CountAsync(cancellationToken);
        var rows = await Sort(publications, request.Sort).Skip(skip).Take(take)
            .Select(p => new
            {
                p.Id,
                p.Title,
                Authors = p.Contributors.Where(c => c.Role == Metadata.ContributorRoles.Author).OrderBy(c => c.Position).Select(c => c.Contributor!.Name).ToList(),
                p.Language,
                p.Modified,
                p.UnavailableSince,
                HasOverride = p.MetadataOverride != null,
                HasSuggestion = db.MetadataSuggestions.Any(m => m.PublicationId == p.Id && m.Status == SuggestionStatus.Pending),
                Files = p.Files.Count,
            })
            .ToListAsync(cancellationToken);
        return new PagedResult<PublicationListItem>(total, skip, take, [.. rows.Select(r =>
            new PublicationListItem(r.Id, r.Title, r.Authors.Count == 0 ? null : string.Join(", ", r.Authors), r.Language, r.Modified, r.UnavailableSince is not null, r.HasOverride, r.Files, r.HasSuggestion))]);
    }

    private IQueryable<Publication> FilterByStatus(IQueryable<Publication> publications, string? status) => status switch
    {
        PublicationListStatus.Suggested => publications.Where(p => db.MetadataSuggestions.Any(m => m.PublicationId == p.Id && m.Status == SuggestionStatus.Pending)),
        PublicationListStatus.Edited => publications.Where(p => p.MetadataOverride != null),
        PublicationListStatus.NotEdited => publications.Where(p => p.MetadataOverride == null),
        PublicationListStatus.Unavailable => publications.Where(p => p.UnavailableSince != null),
        _ => publications,
    };

    private IQueryable<Publication> Sort(IQueryable<Publication> publications, string? sort) => sort switch
    {
        PublicationListSort.TitleDescending => publications.OrderByDescending(p => p.SortTitle ?? p.Title).ThenByDescending(p => p.Id),
        PublicationListSort.Author => publications
            .OrderBy(p => p.Contributors.Where(c => c.Role == Metadata.ContributorRoles.Author).OrderBy(c => c.Position).Select(c => c.Contributor!.SortAs ?? c.Contributor.Name).FirstOrDefault() == null)
            .ThenBy(p => p.Contributors.Where(c => c.Role == Metadata.ContributorRoles.Author).OrderBy(c => c.Position).Select(c => c.Contributor!.SortAs ?? c.Contributor.Name).FirstOrDefault())
            .ThenBy(p => p.SortTitle ?? p.Title).ThenBy(p => p.Id),
        PublicationListSort.Added => NewestFirst(publications, db.Database.SqlQuery<SortKey>($"SELECT Id, Added AS Key FROM Publications")),
        PublicationListSort.Modified => NewestFirst(publications, db.Database.SqlQuery<SortKey>($"SELECT Id, Modified AS Key FROM Publications")),
        _ => publications.OrderBy(p => p.SortTitle ?? p.Title).ThenBy(p => p.Id),
    };

    private static IQueryable<Publication> NewestFirst(IQueryable<Publication> publications, IQueryable<SortKey> keys) =>
        publications.OrderByDescending(p => keys.Where(k => k.Id == p.Id).Select(k => k.Key).FirstOrDefault()).ThenByDescending(p => p.Id);

    private sealed class SortKey
    {
        public int Id { get; init; }
        public string Key { get; init; } = string.Empty;
    }

    public async Task<PagedResult<FileListItem>> FilesAsync(string state, int? libraryId, int skip, int take, CancellationToken cancellationToken)
    {
        (skip, take) = Window(skip, take);
        var files = db.LibraryFiles.AsNoTracking();
        files = state switch
        {
            FileStates.Missing => files.Where(f => f.IsMissing),
            FileStates.Unindexed => files.Where(f => !f.IsMissing && (f.ScanError != null || f.PublicationId == null)),
            _ => files.Where(f => !f.IsMissing && f.ScanError == null && f.ExtractionVersion < BookExtractor.CurrentExtractionVersion),
        };
        if (libraryId is { } library)
        {
            files = files.Where(f => f.LibraryId == library);
        }

        var total = await files.CountAsync(cancellationToken);
        var rows = await files.OrderBy(f => f.LibraryId).ThenBy(f => f.RelativePath).Skip(skip).Take(take)
            .Select(f => new FileListItem(f.Id, f.LibraryId, f.Library!.Name, f.RelativePath, f.MediaType, f.Length, f.IsMissing, f.MissingSince, f.ScanError, f.PublicationId, f.Publication == null ? null : f.Publication.Title, state))
            .ToListAsync(cancellationToken);
        return new PagedResult<FileListItem>(total, skip, take, rows);
    }

    public async Task<PublicationDetail?> GetAsync(int id, CancellationToken cancellationToken)
    {
        var publication = await db.Publications.AsNoTracking().Where(p => p.Id == id)
            .Select(p => new
            {
                p.Id,
                p.Identifier,
                p.Title,
                p.Added,
                p.Modified,
                p.UnavailableSince,
                HasCover = p.Images.Any(i => i.Rel == CoverStore.FullRel),
                Files = p.Files.OrderBy(f => f.Position).ThenBy(f => f.RelativePath)
                    .Select(f => new PublicationFile(f.Id, f.LibraryId, f.RelativePath, f.MediaType, f.Length, f.IsMissing, f.ScanError)).ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);
        var view = publication is null ? null : await metadata.GetAsync(id, cancellationToken);
        return publication is null || view is null
            ? null
            : new PublicationDetail(publication.Id, publication.Identifier, publication.Title, publication.Added, publication.Modified, publication.UnavailableSince,
                publication.HasCover, covers.HasCustom(publication.Identifier), publication.Files, view);
    }

    public async Task<int> ClearMissingAsync(int? fileId, int? libraryId, CancellationToken cancellationToken)
    {
        var missing = db.LibraryFiles.Where(f => f.IsMissing);
        if (fileId is { } id)
        {
            missing = missing.Where(f => f.Id == id);
        }

        if (libraryId is { } library)
        {
            missing = missing.Where(f => f.LibraryId == library);
        }

        var ids = await missing.Select(f => f.Id).ToListAsync(cancellationToken);
        return ids.Count == 0 ? 0 : await RemoveFileRecordsAsync(ids, cancellationToken);
    }

    public async Task<int> RemoveFileRecordsAsync(IReadOnlyCollection<int> fileIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileIds);
        var publicationIds = await db.LibraryFiles.Where(f => fileIds.Contains(f.Id) && f.PublicationId != null)
            .Select(f => f.PublicationId!.Value).Distinct().ToListAsync(cancellationToken);
        List<string> orphans;
        int removed;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            removed = await db.LibraryFiles.Where(f => fileIds.Contains(f.Id)).ExecuteDeleteAsync(cancellationToken);
            var empty = db.Publications.Where(p => publicationIds.Contains(p.Id) && !p.Files.Any());
            orphans = await empty.Select(p => p.Identifier).ToListAsync(cancellationToken);
            await empty.ExecuteDeleteAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        foreach (var identifier in orphans)
        {
            covers.Remove(identifier);
        }

        return removed;
    }

    public Task<CoverUpdateResult> SetCoverAsync(int id, byte[] image, CancellationToken cancellationToken) => covers.SetCustomAsync(db, id, image, cancellationToken);

    public Task<CoverUpdateResult> ResetCoverAsync(int id, CancellationToken cancellationToken) => covers.ResetAsync(db, id, cancellationToken);

    private static (int Skip, int Take) Window(int skip, int take) => (Math.Max(0, skip), take <= 0 ? 50 : Math.Min(take, MaxTake));
}
