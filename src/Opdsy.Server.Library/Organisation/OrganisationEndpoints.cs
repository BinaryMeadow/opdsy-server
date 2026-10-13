using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Opdsy.Server.Library.Organisation.Import;

namespace Opdsy.Server.Library.Organisation;

public static class OrganisationEndpoints
{
    public const string AdminLibrariesPath = "/api/admin/libraries";

    public static RouteGroupBuilder MapOpdsyOrganisation(this IEndpointRouteBuilder endpoints, string adminPolicy, string? rateLimitPolicy = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(adminPolicy);
        var group = endpoints.MapGroup(AdminLibrariesPath + "/{id:int}").RequireAuthorization(adminPolicy);
        if (rateLimitPolicy is not null)
        {
            group.RequireRateLimiting(rateLimitPolicy);
        }

        group.MapPost("/organisation/preview", PreviewOrganisationAsync);
        group.MapPost("/imports", PreviewImportAsync);
        group.MapGet("/imports", (int id, ImportService service) => TypedResults.Ok(service.List(id)));
        group.MapGet("/imports/{batchId}", (int id, string batchId, ImportService service) => ToResult(service.Get(id, batchId)));
        group.MapPost("/imports/{batchId}/confirm", ConfirmImportAsync);
        group.MapPost("/imports/{batchId}/undo", async (int id, string batchId, HttpContext context, ImportService service, CancellationToken ct) =>
            ToResult(await service.UndoAsync(id, batchId, Actor(context), ct)));
        return group;
    }

    private static async Task<IResult> PreviewOrganisationAsync(int id, OrganisationPreviewRequest? request, OrganisationPreviewService service, CancellationToken ct) =>
        request is null ? MissingBody() : ToResult(await service.PreviewAsync(id, request, ct));

    private static async Task<IResult> PreviewImportAsync(int id, HttpContext context, ImportService service, CancellationToken ct)
    {
        var result = await service.PreviewAsync(id, Actor(context), ct);
        return result.Error is null
            ? TypedResults.Created($"{AdminLibrariesPath}/{id}/imports/{result.Value!.BatchId}", result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> ConfirmImportAsync(int id, string batchId, ConfirmImportRequest? request, HttpContext context, ImportService service, CancellationToken ct) =>
        request is null ? MissingBody() : ToResult(await service.ConfirmAsync(id, batchId, request.Fingerprint, Actor(context), ct));

    private static OrganisationActor Actor(HttpContext context) =>
        new(context.User.Identity?.Name, context.Connection.RemoteIpAddress?.ToString());

    private static ProblemHttpResult MissingBody() =>
        TypedResults.Problem("A request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request");

    private static IResult ToResult<T>(OrganisationResult<T> result) =>
        result.Error is null ? TypedResults.Ok(result.Value) : ToProblem(result.Error);

    private static ProblemHttpResult ToProblem(OrganisationError error) => TypedResults.Problem(
        error.Message,
        statusCode: error.StatusCode,
        title: error.StatusCode switch
        {
            StatusCodes.Status404NotFound => "Not found",
            StatusCodes.Status409Conflict => "Conflict",
            _ => "Bad request",
        });
}
