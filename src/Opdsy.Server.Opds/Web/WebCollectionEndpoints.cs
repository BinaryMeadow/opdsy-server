using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Web;

internal static class WebCollectionEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/collections", (WebCollectionService service, CancellationToken ct) => service.ListAsync(ct));
        group.MapPost("/collections", CreateAsync);
        group.MapPut("/collections/home", async (WebCollectionHomeRequest? request, WebCollectionService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.ArrangeHomeAsync(request, ct)));
        group.MapGet("/collections/{id:int}", GetAsync);
        group.MapPatch("/collections/{id:int}", async (int id, WebCollectionUpdateRequest? request, WebCollectionService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.UpdateAsync(id, request, ct)));
        group.MapDelete("/collections/{id:int}", async (int id, WebCollectionService service, CancellationToken ct) =>
            await service.DeleteAsync(id, ct) ? Results.NoContent() : Problems.NotFound("The collection does not exist."));
        group.MapPost("/collections/{id:int}/items", async (int id, WebCollectionItemsRequest? request, WebCollectionService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.AddItemsAsync(id, request, ct)));
        group.MapPost("/collections/{id:int}/items/remove", async (int id, WebCollectionItemsRequest? request, WebCollectionService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.RemoveItemsAsync(id, request, ct)));
        group.MapDelete("/collections/{id:int}/items/{publicationId:int}", async (int id, int publicationId, WebCollectionService service, CancellationToken ct) =>
            ToResult(await service.RemoveItemsAsync(id, new WebCollectionItemsRequest([publicationId]), ct)));
        group.MapPut("/collections/{id:int}/items/order", async (int id, WebCollectionItemsRequest? request, WebCollectionService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.ReorderAsync(id, request, ct)));
        group.MapGet("/publications/{id:int}/collections", async (int id, WebCollectionService service, CancellationToken ct) =>
            await service.ForPublicationAsync(id, ct) is { } memberships ? Results.Ok(memberships) : Problems.NotFound("The publication does not exist."));
    }

    private static async Task<IResult> CreateAsync(WebCollectionCreateRequest? request, WebCollectionService service, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BodyRequired();
        }

        var result = await service.CreateAsync(request, cancellationToken);
        return result.Problem ?? TypedResults.Created(string.Create(CultureInfo.InvariantCulture, $"{WebLibraryCards.Root}/collections/{result.Value!.Id}"), result.Value);
    }

    private static async Task<IResult> GetAsync(int id, int? skip, int? take, string? order, WebCollectionService service, CancellationToken cancellationToken)
    {
        if (skip is < 0 || take is < 1 or > WebLibraryFilters.MaximumTake)
        {
            return Problems.BadRequest(WebLibraryFilters.PagingError);
        }

        if (!WebCollectionOrders.IsKnown(order))
        {
            return Problems.BadRequest("order must be position, added or title.");
        }

        return await service.GetAsync(id, skip ?? 0, take ?? 50, order, cancellationToken) is { } collection
            ? Results.Ok(collection)
            : Problems.NotFound("The collection does not exist.");
    }

    private static IResult ToResult<T>(CollectionResult<T> result) => result.Problem ?? Results.Ok(result.Value);

    private static ProblemHttpResult BodyRequired() => Problems.BadRequest("A request body is required.");
}
