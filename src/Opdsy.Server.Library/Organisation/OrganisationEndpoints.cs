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
        return group;
    }

    private static async Task<IResult> PreviewOrganisationAsync(int id, OrganisationPreviewRequest? request, OrganisationPreviewService service, CancellationToken ct) =>
        request is null ? MissingBody() : ToResult(await service.PreviewAsync(id, request, ct));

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
