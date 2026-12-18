using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Admin.Publications;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Metadata;

namespace Opdsy.Server.Admin.Collections;

public sealed class CollectionAdminService(OpdsyDbContext db, TimeProvider time, IAuditLog audit)
{
    public const int MaxNameLength = 200;
    public const int MaxDescriptionLength = 2000;
    public const int MaxItems = 10_000;
    public const int MaxIdsPerRequest = 500;
    private const string NotFound = "Collection not found.";

    public async Task<PagedResult<CollectionSummary>> ListAsync(int ownerId, string? query, int skip, int take, CancellationToken cancellationToken)
    {
        (skip, take) = (Math.Max(0, skip), take <= 0 ? 50 : Math.Min(take, PublicationAdminService.MaxTake));
        var collections = Owned(ownerId).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query))
        {
            var pattern = "%" + query.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            collections = collections.Where(c => EF.Functions.Like(c.Name, pattern, "\\"));
        }

        var total = await collections.CountAsync(cancellationToken);
        var items = await Summaries(collections.OrderBy(c => c.Name).ThenBy(c => c.Id).Skip(skip).Take(take)).ToListAsync(cancellationToken);
        return new PagedResult<CollectionSummary>(total, skip, take, items);
    }

    public async Task<IReadOnlyList<CollectionSummary>> ForPublicationAsync(int ownerId, int publicationId, CancellationToken cancellationToken) =>
        await Summaries(Owned(ownerId).AsNoTracking().Where(c => c.Items.Any(i => i.PublicationId == publicationId)).OrderBy(c => c.Name))
            .ToListAsync(cancellationToken);

    public Task<bool> PublicationExistsAsync(int publicationId, CancellationToken cancellationToken) =>
        db.Publications.AnyAsync(p => p.Id == publicationId, cancellationToken);

    public async Task<CollectionDetail?> GetAsync(int ownerId, int id, CancellationToken cancellationToken)
    {
        var collection = await Owned(ownerId).AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (collection is null)
        {
            return null;
        }

        var rows = await db.CollectionItems.AsNoTracking().Where(i => i.CollectionId == id).OrderBy(i => i.Position).ThenBy(i => i.PublicationId)
            .Select(i => new
            {
                i.PublicationId,
                i.Position,
                i.Publication!.Title,
                Authors = i.Publication.Contributors.Where(c => c.Role == ContributorRoles.Author).OrderBy(c => c.Position).Select(c => c.Contributor!.Name).ToList(),
                Unavailable = i.Publication.UnavailableSince != null,
            })
            .ToListAsync(cancellationToken);
        return new CollectionDetail(collection.Id, collection.Name, collection.Description, collection.CreatedAt, collection.UpdatedAt, [.. rows.Select(r =>
            new CollectionItemSummary(r.PublicationId, r.Position, r.Title, r.Authors.Count == 0 ? null : string.Join(", ", r.Authors), r.Unavailable))]);
    }

    public async Task<AdminResult<CollectionSummary>> CreateAsync(CollectionRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        if (Validate(request) is { } invalid)
        {
            return AdminResult.Fail<CollectionSummary>(StatusCodes.Status400BadRequest, invalid);
        }

        if (actor.UserId is not { } ownerId)
        {
            return NoOwner<CollectionSummary>();
        }

        var name = request.Name!.Trim();
        if (await NameTakenAsync(ownerId, name, null, cancellationToken))
        {
            return Duplicate<CollectionSummary>();
        }

        var now = time.GetUtcNow();
        var collection = new Collection { Uid = Guid.NewGuid(), OwnerUserId = ownerId, Name = name, Description = Clean(request.Description), CreatedAt = now, UpdatedAt = now };
        db.Collections.Add(collection);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.CollectionCreated, actor, $"Created collection {collection.Id} '{collection.Name}'."), cancellationToken);
        return AdminResult.Ok(await SummaryAsync(collection.Id, cancellationToken));
    }

    public async Task<AdminResult<CollectionSummary>> UpdateAsync(int id, CollectionRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        if (Validate(request) is { } invalid)
        {
            return AdminResult.Fail<CollectionSummary>(StatusCodes.Status400BadRequest, invalid);
        }

        var collection = await Owned(actor.UserId).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (collection is null)
        {
            return Missing<CollectionSummary>();
        }

        var name = request.Name!.Trim();
        if (await NameTakenAsync(collection.OwnerUserId, name, id, cancellationToken))
        {
            return Duplicate<CollectionSummary>();
        }

        collection.Name = name;
        collection.Description = Clean(request.Description);
        collection.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.CollectionUpdated, actor, $"Updated collection {id} '{name}'."), cancellationToken);
        return AdminResult.Ok(await SummaryAsync(id, cancellationToken));
    }

    public async Task<AdminResult<bool>> DeleteAsync(int id, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var collection = await Owned(actor.UserId).Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (collection is null)
        {
            return Missing<bool>();
        }

        var now = time.GetUtcNow();
        collection.Items.Clear();
        collection.DeletedAt = now;
        collection.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.CollectionDeleted, actor, $"Deleted collection {id} '{collection.Name}'."), cancellationToken);
        return AdminResult.Ok(true);
    }

    public async Task<AdminResult<CollectionDetail>> AddItemsAsync(int id, CollectionItemsRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        var ids = request.PublicationIds?.Distinct().ToList();
        if (ids is not { Count: > 0 and <= MaxIdsPerRequest })
        {
            return AdminResult.Fail<CollectionDetail>(StatusCodes.Status400BadRequest, $"Give between 1 and {MaxIdsPerRequest} publication ids.");
        }

        var collection = await Owned(actor.UserId).Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (collection is null)
        {
            return Missing<CollectionDetail>();
        }

        var known = await db.Publications.Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken);
        if (known.Count != ids.Count)
        {
            return AdminResult.Fail<CollectionDetail>(StatusCodes.Status400BadRequest, "One or more publications do not exist.", [.. ids.Except(known).Select(i => $"Publication {i} does not exist.")]);
        }

        var present = collection.Items.Select(i => i.PublicationId).ToHashSet();
        var added = ids.Where(i => !present.Contains(i)).ToList();
        if (collection.Items.Count + added.Count > MaxItems)
        {
            return AdminResult.Fail<CollectionDetail>(StatusCodes.Status409Conflict, $"A collection may hold at most {MaxItems} publications.");
        }

        var next = collection.Items.Count == 0 ? 0 : collection.Items.Max(i => i.Position) + 1;
        foreach (var publicationId in added)
        {
            collection.Items.Add(new CollectionItem { PublicationId = publicationId, Position = next++, AddedAt = time.GetUtcNow() });
        }

        return await TouchAsync(collection, actor, $"Added {added.Count} publications to collection {id}.", cancellationToken);
    }

    public async Task<AdminResult<CollectionMatchResult>> AddMatchingAsync(int id, CollectionMatchRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        if (!PublicationListStatus.IsKnown(request.Status))
        {
            return AdminResult.Fail<CollectionMatchResult>(StatusCodes.Status400BadRequest, "Status must be suggested, edited, not-edited or unavailable.");
        }

        var collection = await Owned(actor.UserId).Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (collection is null)
        {
            return Missing<CollectionMatchResult>();
        }

        var filter = new PublicationListQuery(request.Query, request.LibraryId, request.Status, null, 0, 0, request.Author, request.Series);
        var matching = await PublicationFilter.Sort(db, PublicationFilter.Apply(db, filter), null).Select(p => p.Id).Take(MaxItems + 1).ToListAsync(cancellationToken);
        var present = collection.Items.Select(i => i.PublicationId).ToHashSet();
        var added = matching.Where(i => !present.Contains(i)).ToList();
        if (matching.Count > MaxItems || collection.Items.Count + added.Count > MaxItems)
        {
            return AdminResult.Fail<CollectionMatchResult>(StatusCodes.Status409Conflict, $"A collection may hold at most {MaxItems} publications.");
        }

        var next = collection.Items.Count == 0 ? 0 : collection.Items.Max(i => i.Position) + 1;
        foreach (var publicationId in added)
        {
            collection.Items.Add(new CollectionItem { PublicationId = publicationId, Position = next++, AddedAt = time.GetUtcNow() });
        }

        var result = await TouchAsync(collection, actor, $"Added {added.Count} matching publications to collection {id}.", cancellationToken);
        return AdminResult.Ok(new CollectionMatchResult(matching.Count, added.Count, result.Value!));
    }

    public async Task<AdminResult<CollectionDetail>> RemoveItemAsync(int id, int publicationId, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var collection = await Owned(actor.UserId).Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (collection is null)
        {
            return Missing<CollectionDetail>();
        }

        var item = collection.Items.FirstOrDefault(i => i.PublicationId == publicationId);
        if (item is null)
        {
            return AdminResult.Fail<CollectionDetail>(StatusCodes.Status404NotFound, "The publication is not in the collection.");
        }

        collection.Items.Remove(item);
        var position = 0;
        foreach (var remaining in collection.Items.OrderBy(i => i.Position).ThenBy(i => i.PublicationId))
        {
            remaining.Position = position++;
        }

        return await TouchAsync(collection, actor, $"Removed publication {publicationId} from collection {id}.", cancellationToken);
    }

    public async Task<AdminResult<CollectionDetail>> ReorderAsync(int id, CollectionItemsRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        var collection = await Owned(actor.UserId).Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (collection is null)
        {
            return Missing<CollectionDetail>();
        }

        var order = request.PublicationIds ?? [];
        var current = collection.Items.ToDictionary(i => i.PublicationId);
        if (order.Count != current.Count || order.Distinct().Count() != order.Count || !order.All(current.ContainsKey))
        {
            return AdminResult.Fail<CollectionDetail>(StatusCodes.Status400BadRequest, "The order must list every publication in the collection exactly once.");
        }

        for (var index = 0; index < order.Count; index++)
        {
            current[order[index]].Position = index;
        }

        return await TouchAsync(collection, actor, $"Reordered collection {id}.", cancellationToken);
    }

    private async Task<AdminResult<CollectionDetail>> TouchAsync(Collection collection, AuditActor actor, string detail, CancellationToken cancellationToken)
    {
        collection.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEntry(AuditEventTypes.CollectionUpdated, actor, detail), cancellationToken);
        return AdminResult.Ok((await GetAsync(collection.OwnerUserId, collection.Id, cancellationToken))!);
    }

    private async Task<CollectionSummary> SummaryAsync(int id, CancellationToken cancellationToken) =>
        await Summaries(db.Collections.AsNoTracking().Where(c => c.Id == id)).SingleAsync(cancellationToken);

    private static IQueryable<CollectionSummary> Summaries(IQueryable<Collection> collections) =>
        collections.Select(c => new CollectionSummary(
            c.Id,
            c.Name,
            c.Description,
            c.Items.Count,
            c.Items.OrderBy(i => i.Position).ThenBy(i => i.PublicationId).Select(i => (int?)i.PublicationId).FirstOrDefault(),
            c.CreatedAt,
            c.UpdatedAt));

    private IQueryable<Collection> Owned(int? ownerId) =>
        db.Collections.Where(c => c.OwnerUserId == ownerId && c.DeletedAt == null);

    private Task<bool> NameTakenAsync(int ownerId, string name, int? except, CancellationToken cancellationToken) =>
        Owned(ownerId).AnyAsync(c => c.Name == name && c.Id != except, cancellationToken);

    private static string? Validate(CollectionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return "A collection name is required.";
        }

        if (request.Name.Trim().Length > MaxNameLength)
        {
            return $"The collection name must be at most {MaxNameLength} characters.";
        }

        return request.Description is { Length: > MaxDescriptionLength } ? $"The description must be at most {MaxDescriptionLength} characters." : null;
    }

    private static string? Clean(string? description) => string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    private static AdminResult<T> Missing<T>() => AdminResult.Fail<T>(StatusCodes.Status404NotFound, NotFound);

    private static AdminResult<T> NoOwner<T>() => AdminResult.Fail<T>(StatusCodes.Status403Forbidden, "Collections belong to a signed-in user.");

    private static AdminResult<T> Duplicate<T>() => AdminResult.Fail<T>(StatusCodes.Status409Conflict, "A collection with this name already exists.");
}
