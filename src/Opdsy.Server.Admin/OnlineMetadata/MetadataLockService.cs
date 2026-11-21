using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Metadata.Online;

namespace Opdsy.Server.Admin.OnlineMetadata;

public sealed class MetadataLockService(OpdsyDbContext db, IAuditLog audit)
{
    private const int MaxLockedBy = 64;

    public async Task<AdminResult<FieldLocksView>> GetLocksAsync(int publicationId, CancellationToken cancellationToken)
    {
        if (!await db.Publications.AnyAsync(p => p.Id == publicationId, cancellationToken))
        {
            return NotFound<FieldLocksView>();
        }

        return AdminResult.Ok(await LocksViewAsync(publicationId, cancellationToken));
    }

    public async Task<AdminResult<FieldLocksView>> SetLocksAsync(int publicationId, FieldLocksRequest request, AuditActor actor, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        var wanted = (request.Fields ?? []).ToList();
        var unknown = wanted.Where(f => !MetadataFields.IsKnown(f)).Distinct(StringComparer.Ordinal).ToList();
        if (unknown.Count > 0)
        {
            return AdminResult.Fail<FieldLocksView>(StatusCodes.Status400BadRequest, "Some fields cannot be locked.", [.. unknown.Select(f => $"Unknown field '{f}'.")]);
        }

        if (!await db.Publications.AnyAsync(p => p.Id == publicationId, cancellationToken))
        {
            return NotFound<FieldLocksView>();
        }

        var existing = await db.MetadataFieldLocks.Where(l => l.PublicationId == publicationId).ToListAsync(cancellationToken);
        var target = wanted.ToHashSet(StringComparer.Ordinal);
        var removed = existing.Where(l => !target.Contains(l.Field)).ToList();
        var added = target.Where(f => existing.All(l => l.Field != f)).Order(StringComparer.Ordinal).ToList();
        db.MetadataFieldLocks.RemoveRange(removed);
        var lockedBy = actor.UserName is { Length: > MaxLockedBy } name ? name[..MaxLockedBy] : actor.UserName;
        db.MetadataFieldLocks.AddRange(added.Select(f => new MetadataFieldLock { PublicationId = publicationId, Field = f, LockedBy = lockedBy, LockedAt = now }));
        await db.SaveChangesAsync(cancellationToken);
        if (removed.Count > 0 || added.Count > 0)
        {
            var detail = $"Publication {publicationId}: locked [{string.Join(", ", added)}], unlocked [{string.Join(", ", removed.Select(l => l.Field).Order(StringComparer.Ordinal))}].";
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.MetadataLocksChanged, actor, detail), cancellationToken);
        }

        return AdminResult.Ok(await LocksViewAsync(publicationId, cancellationToken));
    }


    private async Task<FieldLocksView> LocksViewAsync(int publicationId, CancellationToken cancellationToken)
    {
        var locks = await db.MetadataFieldLocks.AsNoTracking().Where(l => l.PublicationId == publicationId).OrderBy(l => l.Field).ToListAsync(cancellationToken);
        return new FieldLocksView(publicationId, [.. locks.Select(l => new FieldLockView(l.Field, l.LockedBy, l.LockedAt))], MetadataFields.All);
    }

    private static AdminResult<T> NotFound<T>() => AdminResult.Fail<T>(StatusCodes.Status404NotFound, "The publication does not exist.");
}
