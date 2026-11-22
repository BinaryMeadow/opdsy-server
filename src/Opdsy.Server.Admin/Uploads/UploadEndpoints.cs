using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Library.Organisation.Import;

namespace Opdsy.Server.Admin.Uploads;

internal static class UploadEndpoints
{
    private const string NoIncoming = "The library has no incoming folder.";

    public static void Map(RouteGroupBuilder admin)
    {
        admin.MapPost("/libraries/{id:int}/uploads", UploadAsync);
        admin.MapGet("/libraries/{id:int}/incoming", (int id, IncomingFolderService service) =>
            service.StatusOf(id) is { } status ? Results.Ok(status) : NotFound());
        admin.MapPost("/libraries/{id:int}/incoming/check", async (int id, IncomingFolderService service, CancellationToken ct) =>
            await service.CheckNowAsync(id, ct) is { } status ? Results.Ok(status) : NotFound());
    }

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult NotFound() => TypedResults.Problem(NoIncoming, statusCode: StatusCodes.Status404NotFound, title: "Not found");

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult TooLarge(UploadOptions options) =>
        TypedResults.Problem($"The upload is too large. Each file can be up to {options.MaxFileMegabytes} MB.", statusCode: StatusCodes.Status413PayloadTooLarge, title: "Too large");

    private static async Task<IResult> UploadAsync(int id, HttpContext context, UploadService service, IOptions<UploadOptions> options, CancellationToken ct)
    {
        var cap = (options.Value.MaxFileBytes + 1024 * 1024) * options.Value.MaxFiles;
        if (context.Request.ContentLength > cap)
        {
            return TooLarge(options.Value);
        }

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = cap;
        }

        OrganisationResult<UploadResult> result;
        try
        {
            result = await service.UploadAsync(id, context.Request, AuditActor.From(context), ct);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return TooLarge(options.Value);
        }

        return result.Error is { } error
            ? TypedResults.Problem(error.Message, statusCode: error.StatusCode, title: error.StatusCode switch
            {
                StatusCodes.Status404NotFound => "Not found",
                StatusCodes.Status409Conflict => "Conflict",
                _ => "Bad request",
            })
            : TypedResults.Ok(result.Value);
    }
}
