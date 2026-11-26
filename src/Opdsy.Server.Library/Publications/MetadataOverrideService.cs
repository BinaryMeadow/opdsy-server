using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Organisation;
using Opdsy.Server.Metadata;

namespace Opdsy.Server.Library.Publications;

public sealed record MetadataEditSummary(long Id, string Kind, MetadataOverride? Override, long? RestoredFromId, string? EditedBy, DateTimeOffset EditedAt);

public sealed record MetadataEditRecord(string Kind, MetadataOverride? Override, string? EditedBy, DateTimeOffset EditedAt);

public sealed record PublicationMetadataRecord(int PublicationId, MetadataOverride? Override, IReadOnlyList<MetadataEditRecord> History);

public static class MetadataEditKinds
{
    public const string Edit = "edit";
    public const string Clear = "clear";
    public const string Rollback = "rollback";

    public static bool IsKnown(string? kind) => kind is Edit or Clear or Rollback;
}

public sealed class MetadataOverrideService(OpdsyDbContext db, TimeProvider timeProvider, FolderIndexer folders)
{
    public const int MaxHistory = 200;

    public async Task<PublicationMetadataView?> GetAsync(int publicationId, CancellationToken cancellationToken)
    {
        var publication = await db.Publications.AsNoTracking().Include(p => p.MetadataOverride)
            .FirstOrDefaultAsync(p => p.Id == publicationId, cancellationToken);
        return publication is null ? null : View(publication);
    }

    public Task<PublicationMetadataView?> SetAsync(int publicationId, MetadataOverride value, CancellationToken cancellationToken) =>
        SetAsync(publicationId, value, null, cancellationToken);

    public async Task<PublicationMetadataView?> SetAsync(int publicationId, MetadataOverride value, string? editedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(value);
        var publication = await LoadAsync(publicationId, cancellationToken);
        if (publication is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var json = WriteOverride(publication, value, now);
        Record(publication.Id, MetadataEditKinds.Edit, json, null, editedBy, now);
        return await ApplyAsync(publication, now, cancellationToken);
    }

    public Task<PublicationMetadataView?> ClearAsync(int publicationId, CancellationToken cancellationToken) =>
        ClearAsync(publicationId, null, cancellationToken);

    public async Task<PublicationMetadataView?> ClearAsync(int publicationId, string? editedBy, CancellationToken cancellationToken)
    {
        var publication = await LoadAsync(publicationId, cancellationToken);
        if (publication is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        RemoveOverride(publication);
        Record(publication.Id, MetadataEditKinds.Clear, null, null, editedBy, now);
        return await ApplyAsync(publication, now, cancellationToken);
    }

    public async Task<IReadOnlyList<MetadataEditSummary>?> HistoryAsync(int publicationId, CancellationToken cancellationToken)
    {
        if (!await db.Publications.AnyAsync(p => p.Id == publicationId, cancellationToken))
        {
            return null;
        }

        var edits = await db.MetadataEdits.AsNoTracking().Where(e => e.PublicationId == publicationId)
            .OrderByDescending(e => e.Id).Take(MaxHistory).ToListAsync(cancellationToken);
        return [.. edits.Select(e => new MetadataEditSummary(e.Id, e.Kind, LibraryJsonContext.ReadOverride(e.Metadata), e.RestoredFromId, e.EditedBy, e.EditedAt))];
    }

    public async Task<PublicationMetadataView?> RollbackAsync(int publicationId, long editId, string? editedBy, CancellationToken cancellationToken)
    {
        var edit = await db.MetadataEdits.AsNoTracking().FirstOrDefaultAsync(e => e.Id == editId && e.PublicationId == publicationId, cancellationToken);
        var publication = edit is null ? null : await LoadAsync(publicationId, cancellationToken);
        if (edit is null || publication is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var restored = LibraryJsonContext.ReadOverride(edit.Metadata);
        var json = restored is null ? null : WriteOverride(publication, restored, now);
        if (restored is null)
        {
            RemoveOverride(publication);
        }

        Record(publication.Id, MetadataEditKinds.Rollback, json, edit.Id, editedBy, now);
        return await ApplyAsync(publication, now, cancellationToken);
    }

    public async Task<IReadOnlyList<PublicationMetadataRecord>> ExportAsync(CancellationToken cancellationToken)
    {
        var overrides = await db.MetadataOverrides.AsNoTracking().ToDictionaryAsync(o => o.PublicationId, o => o.Metadata, cancellationToken);
        var edits = (await db.MetadataEdits.AsNoTracking().OrderBy(e => e.Id).ToListAsync(cancellationToken)).ToLookup(e => e.PublicationId);
        return [.. overrides.Keys.Union(edits.Select(g => g.Key)).Order().Select(id => new PublicationMetadataRecord(
            id,
            LibraryJsonContext.ReadOverride(overrides.GetValueOrDefault(id)),
            [.. edits[id].TakeLast(MaxHistory).Select(e => new MetadataEditRecord(e.Kind, LibraryJsonContext.ReadOverride(e.Metadata), e.EditedBy, e.EditedAt))]))];
    }

    public async Task<bool> ImportAsync(int publicationId, MetadataOverride? current, IReadOnlyList<MetadataEditRecord> history, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(history);
        var publication = await LoadAsync(publicationId, cancellationToken);
        if (publication is null || publication.MetadataOverride is not null || (current is null && history.Count == 0)
            || await db.MetadataEdits.AnyAsync(e => e.PublicationId == publicationId, cancellationToken))
        {
            return false;
        }

        foreach (var edit in history.OrderBy(e => e.EditedAt))
        {
            var json = edit.Override is null ? null : LibraryJsonContext.Write(edit.Override with { Description = DescriptionSanitiser.Sanitise(edit.Override.Description) });
            Record(publication.Id, edit.Kind, json, null, edit.EditedBy, edit.EditedAt);
        }

        var now = timeProvider.GetUtcNow();
        if (current is not null)
        {
            WriteOverride(publication, current, now);
        }

        await ApplyAsync(publication, now, cancellationToken);
        return true;
    }

    private static string WriteOverride(Publication publication, MetadataOverride value, DateTimeOffset now)
    {
        publication.MetadataOverride ??= new PublicationMetadataOverride { Metadata = "{}" };
        publication.MetadataOverride.Metadata = LibraryJsonContext.Write(value with
        {
            Description = DescriptionSanitiser.Sanitise(value.Description),
            Rating = value.Rating is { } rating ? BookRating.Create(rating.Value, rating.Count, rating.Source) : null,
        });
        publication.MetadataOverride.UpdatedAt = now;
        return publication.MetadataOverride.Metadata;
    }

    private void RemoveOverride(Publication publication)
    {
        if (publication.MetadataOverride is not null)
        {
            db.MetadataOverrides.Remove(publication.MetadataOverride);
            publication.MetadataOverride = null;
        }
    }

    private void Record(int publicationId, string kind, string? metadata, long? restoredFromId, string? editedBy, DateTimeOffset now) =>
        db.MetadataEdits.Add(new PublicationMetadataEdit
        {
            PublicationId = publicationId,
            Kind = kind,
            Metadata = metadata,
            RestoredFromId = restoredFromId,
            EditedBy = editedBy is { Length: > 64 } ? editedBy[..64] : editedBy,
            EditedAt = now,
        });

    private Task<Publication?> LoadAsync(int publicationId, CancellationToken cancellationToken) =>
        db.Publications.Include(p => p.MetadataOverride).FirstOrDefaultAsync(p => p.Id == publicationId, cancellationToken);

    private async Task<PublicationMetadataView> ApplyAsync(Publication publication, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var view = View(publication);
        await PublicationMetadataApplier.ApplyAsync(db, publication, view.Effective, cancellationToken);
        publication.Modified = now;
        await db.SaveChangesAsync(cancellationToken);
        var libraries = await db.LibraryFiles.Where(f => f.PublicationId == publication.Id).Select(f => f.LibraryId).Distinct().ToListAsync(cancellationToken);
        foreach (var libraryId in libraries)
        {
            await folders.RefreshAsync(db, libraryId, onlyUnindexed: false, publication.Id, cancellationToken);
        }

        return view;
    }

    private static PublicationMetadataView View(Publication publication)
    {
        var extracted = LibraryJsonContext.ReadMetadata(publication.ExtractedMetadata);
        var value = LibraryJsonContext.ReadOverride(publication.MetadataOverride?.Metadata);
        return new PublicationMetadataView(extracted, value, EffectiveMetadata.Merge(extracted, value));
    }
}
