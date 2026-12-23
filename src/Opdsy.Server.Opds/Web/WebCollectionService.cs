using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Web;

internal readonly record struct CollectionResult<T>(T? Value, IResult? Problem)
{
    public static implicit operator CollectionResult<T>(T value) => new(value, null);
}

internal sealed class WebCollectionService(CatalogueQueries queries, WebLibraryCards cards, TimeProvider time)
{
    private const int MosaicSize = 4;
    private static readonly string[] SmallImages = ["thumbnail-256", "thumbnail-512", "cover"];

    public async Task<List<WebCollectionSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var summaries = await SummariesAsync(queries.OwnCollections(), cancellationToken);
        return [.. summaries.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Id)];
    }

    public async Task<WebCollectionDetail?> GetAsync(int id, int skip, int take, string? order, CancellationToken cancellationToken)
    {
        var collection = await queries.OwnCollections().Where(c => c.Id == id)
            .Select(c => new { c.Id, c.Name, c.Description, c.UpdatedAt, c.ShowOnHome })
            .FirstOrDefaultAsync(cancellationToken);
        if (collection is null)
        {
            return null;
        }

        var ids = await OrderedAsync(id, order ?? WebCollectionOrders.Position, cancellationToken);
        return new WebCollectionDetail(
            collection.Id,
            collection.Name,
            collection.Description,
            collection.UpdatedAt,
            ids.Count,
            await cards.CardsAsync([.. ids.Skip(skip).Take(take)], cancellationToken),
            collection.ShowOnHome,
            order ?? WebCollectionOrders.Position);
    }

    public async Task<List<WebCollectionMembership>?> ForPublicationAsync(int publicationId, CancellationToken cancellationToken)
    {
        if (!await queries.Reachable().AnyAsync(p => p.Id == publicationId, cancellationToken))
        {
            return null;
        }

        var files = queries.VisibleFiles();
        var rows = await queries.OwnCollections()
            .Select(c => new WebCollectionMembership(
                c.Id,
                c.Name,
                c.Items.Count(i => files.Any(f => f.PublicationId == i.PublicationId)),
                c.Items.Any(i => i.PublicationId == publicationId)))
            .ToListAsync(cancellationToken);
        return [.. rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Id)];
    }

    public async Task<CollectionResult<WebCollectionSummary>> CreateAsync(WebCollectionCreateRequest request, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } ownerId)
        {
            return Fail<WebCollectionSummary>(TypedResults.Challenge());
        }

        if ((ValidateName(request.Name) ?? ValidateDescription(request.Description)) is { } invalid)
        {
            return Fail<WebCollectionSummary>(Problems.BadRequest(invalid));
        }

        var ids = request.PublicationIds?.Distinct().ToList() ?? [];
        if (ids.Count > CollectionLimits.MaximumIdsPerRequest)
        {
            return Fail<WebCollectionSummary>(Problems.BadRequest(TooManyIds));
        }

        var name = request.Name!.Trim();
        if (await NameTakenAsync(name, null, cancellationToken))
        {
            return Fail<WebCollectionSummary>(Duplicate(name));
        }

        if (!await AllReachableAsync(ids, cancellationToken))
        {
            return Fail<WebCollectionSummary>(Unreachable());
        }

        var now = time.GetUtcNow();
        var collection = new Collection
        {
            Uid = Guid.NewGuid(),
            OwnerUserId = ownerId,
            Name = name,
            Description = Clean(request.Description),
            ShowOnHome = request.ShowOnHome ?? false,
            HomeOrder = request.ShowOnHome == true ? await NextHomeOrderAsync(cancellationToken) : null,
            CreatedAt = now,
            UpdatedAt = now,
        };
        for (var position = 0; position < ids.Count; position++)
        {
            collection.Items.Add(new CollectionItem { PublicationId = ids[position], Position = position, AddedAt = now });
        }

        queries.Db.Collections.Add(collection);
        await queries.Db.SaveChangesAsync(cancellationToken);
        return await SummaryAsync(collection.Id, cancellationToken);
    }

    public async Task<CollectionResult<WebCollectionSummary>> UpdateAsync(int id, WebCollectionUpdateRequest request, CancellationToken cancellationToken)
    {
        if (((request.Name is null ? null : ValidateName(request.Name)) ?? ValidateDescription(request.Description)) is { } invalid)
        {
            return Fail<WebCollectionSummary>(Problems.BadRequest(invalid));
        }

        var collection = await OwnedAsync(id, withItems: false, cancellationToken);
        if (collection is null)
        {
            return Fail<WebCollectionSummary>(Missing());
        }

        if (request.Name?.Trim() is { } name)
        {
            if (await NameTakenAsync(name, id, cancellationToken))
            {
                return Fail<WebCollectionSummary>(Duplicate(name));
            }

            collection.Name = name;
        }

        if (request.Description is not null)
        {
            collection.Description = Clean(request.Description);
        }

        if (request.ShowOnHome is { } show && show != collection.ShowOnHome)
        {
            collection.ShowOnHome = show;
            collection.HomeOrder = show ? await NextHomeOrderAsync(cancellationToken) : null;
        }

        collection.UpdatedAt = time.GetUtcNow();
        await queries.Db.SaveChangesAsync(cancellationToken);
        return await SummaryAsync(id, cancellationToken);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var collection = await OwnedAsync(id, withItems: true, cancellationToken);
        if (collection is null)
        {
            return false;
        }

        var now = time.GetUtcNow();
        collection.Items.Clear();
        collection.ShowOnHome = false;
        collection.HomeOrder = null;
        collection.DeletedAt = now;
        collection.UpdatedAt = now;
        await queries.Db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<CollectionResult<WebCollectionChange>> AddItemsAsync(int id, WebCollectionItemsRequest request, CancellationToken cancellationToken)
    {
        var ids = request.PublicationIds?.Distinct().ToList();
        if (ids is not { Count: > 0 and <= CollectionLimits.MaximumIdsPerRequest })
        {
            return Fail<WebCollectionChange>(Problems.BadRequest(TooManyIds));
        }

        var collection = await OwnedAsync(id, withItems: true, cancellationToken);
        if (collection is null)
        {
            return Fail<WebCollectionChange>(Missing());
        }

        if (!await AllReachableAsync(ids, cancellationToken))
        {
            return Fail<WebCollectionChange>(Unreachable());
        }

        var present = collection.Items.Select(i => i.PublicationId).ToHashSet();
        var added = ids.Where(i => !present.Contains(i)).ToList();
        if (collection.Items.Count + added.Count > CollectionLimits.MaximumItems)
        {
            return Fail<WebCollectionChange>(TypedResults.Problem(
                $"A collection can hold at most {CollectionLimits.MaximumItems} books.", statusCode: StatusCodes.Status409Conflict, title: "Conflict"));
        }

        var now = time.GetUtcNow();
        var next = collection.Items.Count == 0 ? 0 : collection.Items.Max(i => i.Position) + 1;
        foreach (var publicationId in added)
        {
            collection.Items.Add(new CollectionItem { PublicationId = publicationId, Position = next++, AddedAt = now });
        }

        return await TouchAsync(collection, added.Count, cancellationToken);
    }

    public async Task<CollectionResult<WebCollectionChange>> RemoveItemsAsync(int id, WebCollectionItemsRequest request, CancellationToken cancellationToken)
    {
        var ids = request.PublicationIds?.ToHashSet();
        if (ids is not { Count: > 0 and <= CollectionLimits.MaximumIdsPerRequest })
        {
            return Fail<WebCollectionChange>(Problems.BadRequest(TooManyIds));
        }

        var collection = await OwnedAsync(id, withItems: true, cancellationToken);
        if (collection is null)
        {
            return Fail<WebCollectionChange>(Missing());
        }

        var removed = collection.Items.Where(i => ids.Contains(i.PublicationId)).ToList();
        foreach (var item in removed)
        {
            collection.Items.Remove(item);
        }

        var position = 0;
        foreach (var remaining in collection.Items.OrderBy(i => i.Position).ThenBy(i => i.PublicationId))
        {
            remaining.Position = position++;
        }

        return await TouchAsync(collection, removed.Count, cancellationToken);
    }

    public async Task<CollectionResult<WebCollectionChange>> ReorderAsync(int id, WebCollectionItemsRequest request, CancellationToken cancellationToken)
    {
        var order = request.PublicationIds ?? [];
        if (order.Count is 0 or > CollectionLimits.MaximumIdsPerRequest || order.Distinct().Count() != order.Count)
        {
            return Fail<WebCollectionChange>(Problems.BadRequest($"List between 1 and {CollectionLimits.MaximumIdsPerRequest} different books."));
        }

        var collection = await OwnedAsync(id, withItems: true, cancellationToken);
        if (collection is null)
        {
            return Fail<WebCollectionChange>(Missing());
        }

        var current = collection.Items.ToDictionary(i => i.PublicationId);
        if (!order.All(current.ContainsKey))
        {
            return Fail<WebCollectionChange>(Problems.BadRequest("Every book in the order must already be in the collection."));
        }

        // The listed books swap places only amongst the positions they already hold, so books on other pages or in hidden libraries stay put.
        var slots = order.Select(p => current[p].Position).Order().ToList();
        for (var index = 0; index < order.Count; index++)
        {
            current[order[index]].Position = slots[index];
        }

        return await TouchAsync(collection, order.Count, cancellationToken);
    }

    public async Task<CollectionResult<List<WebCollectionSummary>>> ArrangeHomeAsync(WebCollectionHomeRequest request, CancellationToken cancellationToken)
    {
        var ids = request.Ids ?? [];
        if (ids.Distinct().Count() != ids.Count)
        {
            return Fail<List<WebCollectionSummary>>(Problems.BadRequest("Each collection can appear only once."));
        }

        var userId = queries.Scope.UserId;
        var owned = await queries.Db.Collections.Where(c => c.OwnerUserId == userId && c.DeletedAt == null).ToListAsync(cancellationToken);
        var byId = owned.ToDictionary(c => c.Id);
        if (!ids.All(byId.ContainsKey))
        {
            return Fail<List<WebCollectionSummary>>(Missing());
        }

        var now = time.GetUtcNow();
        var order = ids.Select((collectionId, index) => (collectionId, index)).ToDictionary(x => x.collectionId, x => (int?)x.index);
        foreach (var collection in owned)
        {
            var show = order.TryGetValue(collection.Id, out var homeOrder);
            if (collection.ShowOnHome != show || collection.HomeOrder != homeOrder)
            {
                collection.ShowOnHome = show;
                collection.HomeOrder = homeOrder;
                collection.UpdatedAt = now;
            }
        }

        await queries.Db.SaveChangesAsync(cancellationToken);
        return await ListAsync(cancellationToken);
    }

    public async Task<List<(WebCollectionSummary Summary, List<int> Ids)>> HomeRowsAsync(int size, CancellationToken cancellationToken)
    {
        var rows = new List<(WebCollectionSummary, List<int>)>();
        if (queries.Scope.UserId is null)
        {
            return rows;
        }

        var shown = await queries.OwnCollections().Where(c => c.ShowOnHome).ToListAsync(cancellationToken);
        foreach (var collection in shown.OrderBy(c => c.HomeOrder ?? int.MaxValue).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var ids = await queries.CollectionOrderAsync(collection.Id, queries.Visible(), cancellationToken);
            if (ids.Count > 0)
            {
                rows.Add((new WebCollectionSummary(collection.Id, collection.Name, collection.Description, ids.Count, ids[0], null, collection.UpdatedAt, true, collection.HomeOrder), [.. ids.Take(size)]));
            }
        }

        return rows;
    }

    private async Task<List<int>> OrderedAsync(int id, string order, CancellationToken cancellationToken)
    {
        if (order == WebCollectionOrders.Position)
        {
            return await queries.CollectionOrderAsync(id, queries.Visible(), cancellationToken);
        }

        var visible = queries.Visible();
        var items = queries.Db.CollectionItems.AsNoTracking().Where(i => i.CollectionId == id && visible.Any(p => p.Id == i.PublicationId));
        var ordered = order == WebCollectionOrders.Added
            ? items.OrderByDescending(i => i.AddedAt).ThenBy(i => i.Position)
            : items.OrderBy(i => EF.Functions.Collate(i.Publication!.SortTitle ?? i.Publication.Title, NaturalCollation.Name)).ThenBy(i => i.Position);
        return await ordered.Select(i => i.PublicationId).ToListAsync(cancellationToken);
    }

    private async Task<WebCollectionChange> TouchAsync(Collection collection, int changed, CancellationToken cancellationToken)
    {
        collection.UpdatedAt = time.GetUtcNow();
        await queries.Db.SaveChangesAsync(cancellationToken);
        return new WebCollectionChange(await SummaryAsync(collection.Id, cancellationToken), changed);
    }

    private async Task<WebCollectionSummary> SummaryAsync(int id, CancellationToken cancellationToken) =>
        (await SummariesAsync(queries.Db.Collections.AsNoTracking().Where(c => c.Id == id), cancellationToken)).Single();

    private async Task<List<WebCollectionSummary>> SummariesAsync(IQueryable<Collection> collections, CancellationToken cancellationToken)
    {
        var files = queries.VisibleFiles();
        var rows = await collections
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.Description,
                c.UpdatedAt,
                c.ShowOnHome,
                c.HomeOrder,
                Count = c.Items.Count(i => files.Any(f => f.PublicationId == i.PublicationId)),
                First = c.Items.Where(i => files.Any(f => f.PublicationId == i.PublicationId))
                    .OrderBy(i => i.Position).ThenBy(i => i.PublicationId)
                    .Select(i => i.PublicationId).Take(MosaicSize).ToList(),
            })
            .ToListAsync(cancellationToken);
        var coverIds = rows.SelectMany(r => r.First).Distinct().ToList();
        var images = await queries.Db.Images.AsNoTracking().Where(i => coverIds.Contains(i.PublicationId)).ToListAsync(cancellationToken);
        return [.. rows.Select(r =>
        {
            var covers = r.First.Select(p => CoverOf(p, images)).OfType<string>().ToList();
            int? first = r.First.Count == 0 ? null : r.First[0];
            return new WebCollectionSummary(r.Id, r.Name, r.Description, r.Count, first, first is { } f ? CoverOf(f, images) : null, r.UpdatedAt, r.ShowOnHome, r.HomeOrder, covers);
        })];
    }

    internal static string? CoverOf(int publicationId, List<Image> images)
    {
        var publication = new Publication { Id = publicationId, Identifier = string.Empty, Title = string.Empty };
        foreach (var image in images.Where(i => i.PublicationId == publicationId))
        {
            publication.Images.Add(image);
        }

        return WebLibraryCards.Cover(publication, SmallImages);
    }

    private Task<Collection?> OwnedAsync(int id, bool withItems, CancellationToken cancellationToken)
    {
        var userId = queries.Scope.UserId;
        var collections = queries.Db.Collections.Where(c => userId != null && c.OwnerUserId == userId && c.DeletedAt == null && c.Id == id);
        return (withItems ? collections.Include(c => c.Items) : collections).FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<int> NextHomeOrderAsync(CancellationToken cancellationToken) =>
        (await queries.OwnCollections().Where(c => c.ShowOnHome).MaxAsync(c => c.HomeOrder, cancellationToken) ?? -1) + 1;

    private Task<bool> NameTakenAsync(string name, int? except, CancellationToken cancellationToken)
    {
        var pattern = name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
        return queries.OwnCollections().AnyAsync(c => EF.Functions.Like(c.Name, pattern, "\\") && c.Id != except, cancellationToken);
    }

    private async Task<bool> AllReachableAsync(List<int> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 || await queries.Reachable().CountAsync(p => ids.Contains(p.Id), cancellationToken) == ids.Count;

    private static string? ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "A collection name is required.";
        }

        return name.Trim().Length > CollectionLimits.MaximumNameLength
            ? $"The collection name must be at most {CollectionLimits.MaximumNameLength} characters."
            : null;
    }

    private static string? ValidateDescription(string? description) =>
        description?.Trim().Length > CollectionLimits.MaximumDescriptionLength
            ? $"The description must be at most {CollectionLimits.MaximumDescriptionLength} characters."
            : null;

    private static string? Clean(string? description) => string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    private static string TooManyIds => $"Give between 1 and {CollectionLimits.MaximumIdsPerRequest} book ids.";

    private static CollectionResult<T> Fail<T>(IResult problem) => new(default, problem);

    private static ProblemHttpResult Missing() => Problems.NotFound("The collection does not exist.");

    private static ProblemHttpResult Unreachable() => Problems.BadRequest("One or more books are not in your libraries.");

    private static ProblemHttpResult Duplicate(string name) => TypedResults.Problem(
        $"You already have a collection called \"{name}\". Choose another name.", statusCode: StatusCodes.Status409Conflict, title: "Conflict");
}
