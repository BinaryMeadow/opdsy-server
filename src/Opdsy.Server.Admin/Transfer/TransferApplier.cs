using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Publications;

namespace Opdsy.Server.Admin.Transfer;

public sealed record ApplyOutcome(int Metadata, int Progress, int Favourites, PendingTransfer Remaining)
{
    public int Annotations { get; init; }
}

public sealed class TransferApplier(OpdsyDbContext db, MetadataOverrideService metadata, TimeProvider time)
{
    public async Task<ApplyOutcome> ApplyAsync(PendingTransfer transfer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        var locator = await PublicationLocator.LoadAsync(db, cancellationToken);
        var (metadataCount, metadataLeft) = await ApplyMetadataAsync(transfer.Metadata, locator, cancellationToken);
        var (progressCount, progressLeft) = await ApplyProgressAsync(transfer.Progress, locator, cancellationToken);
        var (favouriteCount, favouritesLeft) = await ApplyFavouritesAsync(transfer.Favourites, locator, cancellationToken);
        var (annotationCount, annotationsLeft) = await TransferAnnotations.ApplyAsync(db, transfer.Annotations, locator, cancellationToken);
        return new ApplyOutcome(metadataCount, progressCount, favouriteCount, new PendingTransfer(metadataLeft, progressLeft) { Favourites = favouritesLeft, Annotations = annotationsLeft })
        {
            Annotations = annotationCount,
        };
    }

    private async Task<(int, List<TransferMetadata>)> ApplyMetadataAsync(
        IReadOnlyList<TransferMetadata> items,
        PublicationLocator locator,
        CancellationToken cancellationToken)
    {
        var remaining = new List<TransferMetadata>();
        var applied = 0;
        foreach (var item in items)
        {
            if (locator.Find(item.Library, item.Path) is not { } publicationId)
            {
                remaining.Add(item);
                continue;
            }

            var history = item.History.Select(e => new MetadataEditRecord(e.Kind, e.Override, e.EditedBy, e.EditedAt)).ToList();
            if (await metadata.ImportAsync(publicationId, item.Override, history, cancellationToken))
            {
                applied++;
            }
        }

        return (applied, remaining);
    }

    private async Task<(int, List<TransferProgress>)> ApplyProgressAsync(
        IReadOnlyList<TransferProgress> items,
        PublicationLocator locator,
        CancellationToken cancellationToken)
    {
        var remaining = new List<TransferProgress>();
        if (items.Count == 0)
        {
            return (0, remaining);
        }

        var users = (await db.Users.AsNoTracking().Select(u => new { u.Id, u.UserName }).ToListAsync(cancellationToken))
            .ToDictionary(u => u.UserName, u => u.Id, StringComparer.OrdinalIgnoreCase);
        var existing = (await db.ReadingProgress.AsNoTracking().Select(p => new { p.UserId, p.PublicationId }).ToListAsync(cancellationToken))
            .Select(p => (p.UserId, p.PublicationId)).ToHashSet();
        var now = time.GetUtcNow();
        var applied = 0;
        foreach (var item in items)
        {
            if (!users.TryGetValue(item.UserName, out var userId))
            {
                continue;
            }

            if (locator.Find(item.Library, item.Path) is not { } publicationId)
            {
                remaining.Add(item);
                continue;
            }

            if (existing.Add((userId, publicationId)))
            {
                db.ReadingProgress.Add(ToEntity(item, userId, publicationId, now));
                applied++;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return (applied, remaining);
    }

    private async Task<(int, List<TransferFavourite>)> ApplyFavouritesAsync(
        IReadOnlyList<TransferFavourite> items,
        PublicationLocator locator,
        CancellationToken cancellationToken)
    {
        var remaining = new List<TransferFavourite>();
        if (items.Count == 0)
        {
            return (0, remaining);
        }

        var users = (await db.Users.AsNoTracking().Select(u => new { u.Id, u.UserName }).ToListAsync(cancellationToken))
            .ToDictionary(u => u.UserName, u => u.Id, StringComparer.OrdinalIgnoreCase);
        var existing = (await db.Favourites.AsNoTracking().Select(f => new { f.UserId, f.PublicationId }).ToListAsync(cancellationToken))
            .Select(f => (f.UserId, f.PublicationId)).ToHashSet();
        var applied = 0;
        foreach (var item in items)
        {
            if (!users.TryGetValue(item.UserName, out var userId))
            {
                continue;
            }

            if (locator.Find(item.Library, item.Path) is not { } publicationId)
            {
                remaining.Add(item);
                continue;
            }

            if (existing.Add((userId, publicationId)))
            {
                db.Favourites.Add(new Favourite { UserId = userId, PublicationId = publicationId, AddedAt = item.AddedAt });
                applied++;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return (applied, remaining);
    }

    private static ReadingProgress ToEntity(TransferProgress item, int userId, int publicationId, DateTimeOffset now) => new()
    {
        UserId = userId,
        PublicationId = publicationId,
        Document = item.Document,
        Progression = item.Progression,
        Page = item.Page,
        IsFinished = item.IsFinished,
        Modified = item.Modified,
        UpdatedAt = now,
    };
}
