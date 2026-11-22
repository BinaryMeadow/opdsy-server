using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;

namespace Opdsy.Server.Admin.Dictionaries;

public static class DictionaryEndpoints
{
    public const string ReaderPath = "/api/library/dictionary";

    public static void Map(RouteGroupBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);
        admin.MapGet("/dictionaries", (DictionaryService dictionaries) => TypedResults.Ok(dictionaries.Status()));
        admin.MapPost("/dictionaries/{id}", InstallAsync);
        admin.MapDelete("/dictionaries/{id}", RemoveAsync);
    }

    public static RouteGroupBuilder MapOpdsyDictionary(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(ReaderPath).ExcludeFromDescription();
        group.MapGet("/", (DictionaryService dictionaries) => TypedResults.Ok(new { installed = dictionaries.Installed() }));
        group.MapGet("/define", (string? word, string? phrase, HttpContext context, DictionaryService dictionaries) =>
        {
            context.Response.Headers.CacheControl = "private, max-age=3600";
            return dictionaries.Define(word, phrase) is { } definition
                ? Results.Ok(definition)
                : TypedResults.Problem("No definition was found.", statusCode: StatusCodes.Status404NotFound, title: "Not found");
        });
        return group;
    }

    private static async Task<IResult> InstallAsync(string id, HttpContext context, DictionaryService dictionaries, IAuditLog audit, CancellationToken ct)
    {
        var result = await dictionaries.InstallAsync(id, ct);
        switch (result)
        {
            case DictionaryInstallResult.Installed:
                await audit.WriteAsync(new AuditEntry(AuditEventTypes.DictionaryInstalled, AuditActor.From(context), $"Installed the {id} dictionary."), ct);
                return TypedResults.Ok(dictionaries.Status().First(pack => pack.Id == id));
            case DictionaryInstallResult.UnknownPack:
                return TypedResults.Problem("Dictionary not found.", statusCode: StatusCodes.Status404NotFound, title: "Not found");
            case DictionaryInstallResult.Busy:
                return TypedResults.Problem("A dictionary is already being installed.", statusCode: StatusCodes.Status409Conflict, title: "Busy");
            case DictionaryInstallResult.DownloadFailed:
                return TypedResults.Problem("The dictionary could not be downloaded. Check the server can reach www.binarymeadow.com.", statusCode: StatusCodes.Status502BadGateway, title: "Download failed");
            default:
                return TypedResults.Problem("The downloaded dictionary failed verification and was discarded.", statusCode: StatusCodes.Status502BadGateway, title: "Verification failed");
        }
    }

    private static async Task<IResult> RemoveAsync(string id, HttpContext context, DictionaryService dictionaries, IAuditLog audit, CancellationToken ct)
    {
        if (!await dictionaries.RemoveAsync(id, ct))
        {
            return TypedResults.Problem("Dictionary not installed.", statusCode: StatusCodes.Status404NotFound, title: "Not found");
        }

        await audit.WriteAsync(new AuditEntry(AuditEventTypes.DictionaryRemoved, AuditActor.From(context), $"Removed the {id} dictionary."), ct);
        return Results.NoContent();
    }
}
