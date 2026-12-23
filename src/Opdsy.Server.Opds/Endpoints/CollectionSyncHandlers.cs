using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Web;

namespace Opdsy.Server.Opds.Endpoints;

internal static class CollectionSyncHandlers
{
    public const int MaximumBytes = 1024 * 1024;
    public const int MaximumNameLength = CollectionLimits.MaximumNameLength;
    public const int MaximumDescriptionLength = CollectionLimits.MaximumDescriptionLength;
    public const int MaximumItems = CollectionLimits.MaximumItems;

    public static async Task<IResult> ListAsync(CatalogueQueries queries, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return TypedResults.Challenge();
        }

        var collections = await queries.Db.Collections.AsNoTracking()
            .Where(c => c.OwnerUserId == userId)
            .Include(c => c.Items)
            .ToListAsync(cancellationToken);
        var readable = await ReadableAsync(queries, collections.SelectMany(c => c.Items).Select(i => i.PublicationId), cancellationToken);
        var documents = collections
            .Select(c => ToDocument(c, readable))
            .OrderBy(c => c.HomeOrder ?? int.MaxValue)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.Id)
            .ToList();
        var modified = collections.Count == 0 ? DateTimeOffset.UnixEpoch : collections.Max(c => c.UpdatedAt);
        var body = JsonSerializer.SerializeToUtf8Bytes(new CollectionSyncList(documents), CollectionSyncJsonContext.Default.CollectionSyncList);
        return new OpdsJsonResult(body, "application/json; charset=utf-8", modified);
    }

    public static async Task<IResult> PutAsync(
        HttpContext context,
        Guid id,
        CatalogueQueries queries,
        TimeProvider time,
        IOptions<OpdsOptions> options,
        CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return TypedResults.Challenge();
        }

        var now = time.GetUtcNow();
        var (request, problem) = await ReadAsync(context.Request, id, now + options.Value.ProgressionClockSkew, cancellationToken);
        if (problem is not null)
        {
            return problem;
        }

        var existing = await queries.Db.Collections.Include(c => c.Items).FirstOrDefaultAsync(c => c.Uid == id, cancellationToken);
        if (existing is not null && existing.OwnerUserId != userId)
        {
            return TypedResults.Problem("This collection id is already in use.", statusCode: StatusCodes.Status409Conflict, title: "Conflict");
        }

        if (existing is not null && existing.UpdatedAt > request!.UpdatedAt!.Value)
        {
            return await StoredAsync(queries, existing, StatusCodes.Status200OK, cancellationToken);
        }

        var collection = existing ?? new Collection { Uid = id, OwnerUserId = userId, Name = string.Empty, CreatedAt = now };
        await ApplyAsync(queries, collection, request!, cancellationToken);
        if (existing is null)
        {
            queries.Db.Collections.Add(collection);
        }

        await queries.Db.SaveChangesAsync(cancellationToken);
        return await StoredAsync(queries, collection, existing is null ? StatusCodes.Status201Created : StatusCodes.Status200OK, cancellationToken);
    }

    private static async Task<(CollectionSyncRequest? Request, IResult? Problem)> ReadAsync(HttpRequest http, Guid id, DateTimeOffset latest, CancellationToken cancellationToken)
    {
        if (!IsJson(http.ContentType))
        {
            return (null, TypedResults.Problem("Send the collection as application/json.", statusCode: StatusCodes.Status415UnsupportedMediaType, title: "Unsupported media type"));
        }

        var bytes = await RequestBodies.ReadAsync(http, MaximumBytes, cancellationToken);
        if (bytes is null)
        {
            return (null, Problems.BadRequest($"The collection must be at most {MaximumBytes} bytes."));
        }

        CollectionSyncRequest? request;
        try
        {
            request = JsonSerializer.Deserialize(bytes, CollectionSyncJsonContext.Default.CollectionSyncRequest);
        }
        catch (JsonException)
        {
            return (null, Problems.BadRequest("The body is not valid JSON."));
        }

        var error = ValidateShape(request, id) ?? ValidateValues(request!, latest);
        return error is null ? (request, null) : (null, Problems.BadRequest(error));
    }

    private static async Task ApplyAsync(CatalogueQueries queries, Collection collection, CollectionSyncRequest request, CancellationToken cancellationToken)
    {
        collection.Name = request.Name?.Trim() is { Length: > 0 } name ? name : collection.Name;
        collection.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        collection.ShowOnHome = request.ShowOnHome ?? false;
        collection.HomeOrder = request.HomeOrder;
        collection.UpdatedAt = request.UpdatedAt!.Value.ToUniversalTime();
        collection.DeletedAt = request.DeletedAt?.ToUniversalTime();

        var wanted = collection.DeletedAt is null ? Ordered(request.Items) : [];
        var readable = await ReadableAsync(queries, wanted.Select(i => i.PublicationId), cancellationToken);
        var kept = wanted.Where(i => readable.Contains(i.PublicationId)).ToList();
        var previous = collection.Items.ToDictionary(i => i.PublicationId, i => i.AddedAt);
        collection.Items.Clear();
        for (var position = 0; position < kept.Count; position++)
        {
            var item = kept[position];
            collection.Items.Add(new CollectionItem
            {
                PublicationId = item.PublicationId,
                Position = position,
                AddedAt = item.AddedAt?.ToUniversalTime() ?? (previous.TryGetValue(item.PublicationId, out var added) ? added : collection.UpdatedAt),
            });
        }
    }

    public static async Task<IResult> DeleteAsync(Guid id, CatalogueQueries queries, TimeProvider time, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return TypedResults.Challenge();
        }

        var collection = await queries.Db.Collections.Include(c => c.Items).FirstOrDefaultAsync(c => c.Uid == id && c.OwnerUserId == userId, cancellationToken);
        if (collection is { DeletedAt: null })
        {
            var now = time.GetUtcNow();
            collection.Items.Clear();
            collection.DeletedAt = now;
            collection.UpdatedAt = now;
            await queries.Db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.NoContent();
    }

    private static string? ValidateShape(CollectionSyncRequest? request, Guid id)
    {
        if (request is null)
        {
            return "The body must be a JSON object.";
        }

        if (request.Id is { } bodyId && bodyId != id)
        {
            return "id does not match the URL.";
        }

        var name = request.Name?.Trim();
        if (request.DeletedAt is null && string.IsNullOrEmpty(name))
        {
            return "name is required.";
        }

        if (name?.Length > MaximumNameLength)
        {
            return $"name must be at most {MaximumNameLength} characters.";
        }

        return request.Description?.Trim().Length > MaximumDescriptionLength
            ? $"description must be at most {MaximumDescriptionLength} characters."
            : null;
    }

    private static string? ValidateValues(CollectionSyncRequest request, DateTimeOffset latest)
    {
        if (request.UpdatedAt is not { } updated)
        {
            return "updatedAt is required.";
        }

        if (updated > latest || request.DeletedAt > latest)
        {
            return "updatedAt is in the future. Check the device clock.";
        }

        if (request.Items?.Count > MaximumItems)
        {
            return $"A collection can hold at most {MaximumItems} items.";
        }

        return request.Items?.Any(i => i is null) == true ? "items must not contain null." : null;
    }

    private static List<CollectionSyncItem> Ordered(List<CollectionSyncItem>? items)
    {
        var seen = new HashSet<int>();
        return (items ?? [])
            .Select((item, index) => (item, index))
            .OrderBy(x => x.item.Position ?? int.MaxValue)
            .ThenBy(x => x.index)
            .Select(x => x.item)
            .Where(i => seen.Add(i.PublicationId))
            .ToList();
    }

    private static async Task<HashSet<int>> ReadableAsync(CatalogueQueries queries, IEnumerable<int> ids, CancellationToken cancellationToken)
    {
        var candidates = ids.Distinct().ToList();
        if (candidates.Count == 0)
        {
            return [];
        }

        var readable = await queries.Reachable().Where(p => candidates.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken);
        return [.. readable];
    }

    private static async Task<IResult> StoredAsync(CatalogueQueries queries, Collection collection, int status, CancellationToken cancellationToken)
    {
        var readable = await ReadableAsync(queries, collection.Items.Select(i => i.PublicationId), cancellationToken);
        var body = JsonSerializer.SerializeToUtf8Bytes(ToDocument(collection, readable), CollectionSyncJsonContext.Default.CollectionSyncDocument);
        return new StatusBytesResult(status, body);
    }

    private static CollectionSyncDocument ToDocument(Collection collection, HashSet<int> readable) => new(
        collection.Uid,
        collection.Name,
        collection.Description,
        collection.ShowOnHome,
        collection.HomeOrder,
        collection.UpdatedAt.ToUniversalTime(),
        collection.DeletedAt?.ToUniversalTime(),
        [.. collection.Items
            .Where(i => readable.Contains(i.PublicationId))
            .OrderBy(i => i.Position)
            .Select(i => new CollectionSyncItemDocument(i.PublicationId, i.Position, i.AddedAt.ToUniversalTime()))]);

    private static bool IsJson(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var parsed)
        && string.Equals(parsed.MediaType.Value, "application/json", StringComparison.OrdinalIgnoreCase)
        && (parsed.Charset.Length == 0 || string.Equals(parsed.Charset.Value, "utf-8", StringComparison.OrdinalIgnoreCase));

    private sealed class StatusBytesResult(int status, byte[] body) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = status;
            httpContext.Response.ContentType = "application/json; charset=utf-8";
            httpContext.Response.ContentLength = body.Length;
            await httpContext.Response.Body.WriteAsync(body, httpContext.RequestAborted);
        }
    }
}

internal sealed record CollectionSyncRequest(
    Guid? Id,
    string? Name,
    string? Description,
    bool? ShowOnHome,
    int? HomeOrder,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? DeletedAt,
    List<CollectionSyncItem>? Items);

internal sealed record CollectionSyncItem(int PublicationId, int? Position, DateTimeOffset? AddedAt);

internal sealed record CollectionSyncList(List<CollectionSyncDocument> Collections);

internal sealed record CollectionSyncDocument(
    Guid Id,
    string Name,
    string? Description,
    bool ShowOnHome,
    int? HomeOrder,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeletedAt,
    List<CollectionSyncItemDocument> Items);

internal sealed record CollectionSyncItemDocument(int PublicationId, int Position, DateTimeOffset AddedAt);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(CollectionSyncRequest))]
[JsonSerializable(typeof(CollectionSyncList))]
[JsonSerializable(typeof(CollectionSyncDocument))]
internal sealed partial class CollectionSyncJsonContext : JsonSerializerContext;
