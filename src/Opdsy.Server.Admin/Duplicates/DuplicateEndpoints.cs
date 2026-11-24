using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Opdsy.Server.Admin.Collections;
using Opdsy.Server.Auth.Users;

namespace Opdsy.Server.Admin.Duplicates;

internal static class DuplicateEndpoints
{
    public static void Map(RouteGroupBuilder admin)
    {
        admin.MapGet("/duplicates", ListAsync);
        admin.MapGet("/duplicates/authors", async (int? skip, int? take, AuthorDuplicateService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ListAsync(skip ?? 0, take ?? 50, ct)));
        admin.MapPost("/duplicates/authors/merge", async (AuthorMergeRequest? request, HttpContext context, AuthorDuplicateService service, CancellationToken ct) =>
            CollectionEndpoints.ToResult(await service.MergeAsync(request, AuditActor.From(context), ct)));
        admin.MapDelete("/duplicates/files/{fileId:int}", async (int fileId, HttpContext context, DuplicateService service, CancellationToken ct) =>
        {
            var result = await service.DeleteAsync(fileId, AuditActor.From(context), ct);
            return result.Succeeded ? Results.NoContent() : CollectionEndpoints.Problem(result);
        });
    }

    private static async Task<IResult> ListAsync(string? kind, int? skip, int? take, DuplicateService service, CancellationToken ct)
    {
        if (!Enum.TryParse<DuplicateKind>(kind ?? nameof(DuplicateKind.Exact), ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
        {
            return TypedResults.Problem("The kind must be exact or likely.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request");
        }

        return TypedResults.Ok(await service.ListAsync(parsed, skip ?? 0, take ?? 50, ct));
    }
}
