using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Auth.Users;

namespace Opdsy.Server.Admin.Collections;

internal static class CollectionEndpoints
{
    public static void Map(RouteGroupBuilder admin)
    {
        admin.MapGet("/collections", async (string? q, int? skip, int? take, HttpContext context, CollectionAdminService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ListAsync(Owner(context), q, skip ?? 0, take ?? 50, ct)));
        admin.MapPost("/collections", async (CollectionRequest? request, HttpContext context, CollectionAdminService service, CancellationToken ct) =>
        {
            if (request is null)
            {
                return BodyRequired();
            }

            var result = await service.CreateAsync(request, AuditActor.From(context), ct);
            return result.Succeeded
                ? TypedResults.Created(string.Create(CultureInfo.InvariantCulture, $"/api/admin/collections/{result.Value!.Id}"), result.Value)
                : Problem(result);
        });
        admin.MapGet("/collections/{id:int}", async (int id, HttpContext context, CollectionAdminService service, CancellationToken ct) =>
            await service.GetAsync(Owner(context), id, ct) is { } detail ? Results.Ok(detail) : NotFound("Collection not found."));
        admin.MapPut("/collections/{id:int}", async (int id, CollectionRequest? request, HttpContext context, CollectionAdminService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.UpdateAsync(id, request, AuditActor.From(context), ct)));
        admin.MapDelete("/collections/{id:int}", async (int id, HttpContext context, CollectionAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteAsync(id, AuditActor.From(context), ct);
            return result.Succeeded ? Results.NoContent() : Problem(result);
        });
        admin.MapPost("/collections/{id:int}/items", async (int id, CollectionItemsRequest? request, HttpContext context, CollectionAdminService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.AddItemsAsync(id, request, AuditActor.From(context), ct)));
        admin.MapPost("/collections/{id:int}/items/matching", async (int id, CollectionMatchRequest? request, HttpContext context, CollectionAdminService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.AddMatchingAsync(id, request, AuditActor.From(context), ct)));
        admin.MapPut("/collections/{id:int}/items", async (int id, CollectionItemsRequest? request, HttpContext context, CollectionAdminService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.ReorderAsync(id, request, AuditActor.From(context), ct)));
        admin.MapDelete("/collections/{id:int}/items/{publicationId:int}", async (int id, int publicationId, HttpContext context, CollectionAdminService service, CancellationToken ct) =>
            ToResult(await service.RemoveItemAsync(id, publicationId, AuditActor.From(context), ct)));
        admin.MapGet("/publications/{id:int}/collections", async (int id, HttpContext context, CollectionAdminService service, CancellationToken ct) =>
            await service.PublicationExistsAsync(id, ct) ? Results.Ok(await service.ForPublicationAsync(Owner(context), id, ct)) : NotFound("Publication not found."));
    }

    private static int Owner(HttpContext context) => AuditActor.From(context).UserId ?? 0;

    internal static IResult ToResult<T>(AdminResult<T> result) => result.Succeeded ? Results.Ok(result.Value) : Problem(result);

    internal static IResult Problem<T>(AdminResult<T> result)
    {
        var extensions = result.Errors is null ? null : new Dictionary<string, object?> { ["errors"] = result.Errors };
        return TypedResults.Problem(result.Error, statusCode: result.StatusCode, title: Title(result.StatusCode), extensions: extensions);
    }

    internal static IResult BodyRequired() =>
        TypedResults.Problem("A request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request");

    internal static IResult NotFound(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status404NotFound, title: "Not found");

    private static string Title(int status) => status switch
    {
        StatusCodes.Status403Forbidden => "Forbidden",
        StatusCodes.Status404NotFound => "Not found",
        StatusCodes.Status409Conflict => "Conflict",
        StatusCodes.Status413PayloadTooLarge => "Payload too large",
        _ => "Bad request",
    };
}
