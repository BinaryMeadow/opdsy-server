using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Admin.OnlineMetadata;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Covers;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Metadata.Audio;
using Opdsy.Server.Metadata.Online;

namespace Opdsy.Server.Admin.Publications;

public sealed class PublicationAdminService(OpdsyDbContext db, MetadataOverrideService metadata, CoverStore covers, LibraryCatalogue catalogue, MetadataProviderRegistry providers)
{
    public const int MaxTake = 200;

    public async Task<PagedResult<PublicationListItem>> ListAsync(PublicationListQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (skip, take) = Window(request.Skip, request.Take);
        var publications = PublicationFilter.Apply(db, request);
        var total = await publications.CountAsync(cancellationToken);
        var rows = await PublicationFilter.Sort(db, publications, request.Sort).Skip(skip).Take(take)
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

    public async Task<PagedResult<FileListItem>> FilesAsync(string state, int? libraryId, int skip, int take, CancellationToken cancellationToken)
    {
        (skip, take) = Window(skip, take);
        var files = db.LibraryFiles.AsNoTracking();
        files = state switch
        {
            FileStates.Missing => files.Where(f => f.IsMissing),
            FileStates.Unindexed => files.Where(f => !f.IsMissing && (f.ScanError != null || f.PublicationId == null)),
            _ => files.Where(f => !f.IsMissing && f.ScanError == null && (f.ExtractionVersion < BookExtractor.BaseExtractionVersion
                || (f.ExtractionVersion < BookExtractor.CurrentExtractionVersion && EF.Functions.Like(f.RelativePath, "%" + AudioBookReader.StandaloneExtension)))),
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
                p.MetadataProvider,
                p.MetadataMatchedAt,
                HasCover = p.Images.Any(i => i.Rel == CoverStore.FullRel),
                Files = p.Files.OrderBy(f => f.Position).ThenBy(f => f.RelativePath)
                    .Select(f => new PublicationFile(f.Id, f.LibraryId, f.RelativePath, f.MediaType, f.Length, f.IsMissing, f.ScanError)).ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);
        var view = publication is null ? null : await metadata.GetAsync(id, cancellationToken);
        return publication is null || view is null
            ? null
            : new PublicationDetail(publication.Id, publication.Identifier, publication.Title, publication.Added, publication.Modified, publication.UnavailableSince,
                publication.HasCover, covers.HasCustom(publication.Identifier), publication.Files, view, publication.Files.All(f => f.IsMissing || IsManaged(f.LibraryId)),
                publication.MetadataProvider is { } provider ? new PublicationMatchView(provider, providers.Find(provider)?.Info.Name ?? provider, publication.MetadataMatchedAt) : null);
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

    public async Task<int> RemoveFileRecordsAsync(IReadOnlyCollection<int> fileIds, CancellationToken cancellationToken, bool keepPublicationsWithUserState = true)
    {
        ArgumentNullException.ThrowIfNull(fileIds);
        var publicationIds = await db.LibraryFiles.Where(f => fileIds.Contains(f.Id) && f.PublicationId != null)
            .Select(f => f.PublicationId!.Value).Distinct().ToListAsync(cancellationToken);
        List<string> orphans;
        int removed;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            removed = await db.LibraryFiles.Where(f => fileIds.Contains(f.Id)).ExecuteDeleteAsync(cancellationToken);
            var empty = (keepPublicationsWithUserState ? db.Publications.WithoutFilesOrUserState(db) : db.Publications.Where(p => !p.Files.Any()))
                .Where(p => publicationIds.Contains(p.Id));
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

    public bool IsManaged(int libraryId) => catalogue.DefinitionOf(libraryId)?.Organisation.Mode == OrganisationMode.Managed;

    private static (int Skip, int Take) Window(int skip, int take) => (Math.Max(0, skip), take <= 0 ? 50 : Math.Min(take, MaxTake));
}
