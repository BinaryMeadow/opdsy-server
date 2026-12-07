using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Opdsy.Server.Admin.Collections;
using Opdsy.Server.Admin.Diagnostics;
using Opdsy.Server.Admin.Dictionaries;
using Opdsy.Server.Admin.Duplicates;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Admin.Logs;
using Opdsy.Server.Admin.OnlineMetadata;
using Opdsy.Server.Admin.Publications;
using Opdsy.Server.Admin.Updates;
using Opdsy.Server.Admin.Uploads;
using Opdsy.Server.Admin.Voices;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Library.Covers;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Metadata;

namespace Opdsy.Server.Admin;

public static class AdminEndpoints
{
    public const long MaxCoverBytes = 10 * 1024 * 1024;

    public static IEndpointRouteBuilder MapOpdsyAdmin(this IEndpointRouteBuilder endpoints, string adminPolicy, string rateLimitPolicy)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var admin = endpoints.MapGroup("/api/admin").RequireAuthorization(adminPolicy).RequireRateLimiting(rateLimitPolicy).WithTags("Admin");
        MapLibraries(admin);
        MapPublications(admin);
        MapSystem(admin);
        CollectionEndpoints.Map(admin);
        UploadEndpoints.Map(admin);
        DuplicateEndpoints.Map(admin);
        PublicationDeletionEndpoints.Map(admin);
        OnlineMetadataEndpoints.Map(admin);
        OperationsEndpoints.MapOperations(admin);
        DictionaryEndpoints.Map(admin);
        VoiceEndpoints.Map(admin);
        endpoints.MapOpdsySpeech().RequireAuthorization(AuthConstants.SessionPolicy).RequireRateLimiting(RateLimitPolicies.Pages);
        endpoints.MapOpdsyDictionary().RequireAuthorization(AuthConstants.SessionPolicy).RequireRateLimiting(RateLimitPolicies.Pages);
        return endpoints;
    }

    private static void MapLibraries(RouteGroupBuilder admin)
    {
        admin.MapGet("/libraries", async (HttpContext context, LibraryAdminService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ListAsync(context.Request, ct)));
        admin.MapPost("/libraries", async (LibraryRequest? request, LibraryAdminService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.CreateAsync(request, ct), StatusCodes.Status201Created));
        admin.MapPut("/libraries/order", async (LibraryOrderRequest? request, LibraryAdminService service, CancellationToken ct) =>
            request?.Ids is null ? BodyRequired() : ToResult(await service.ReorderAsync(request.Ids, ct), StatusCodes.Status204NoContent));
        admin.MapPut("/libraries/{id:int}", async (int id, LibraryRequest? request, LibraryAdminService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.UpdateAsync(id, request, ct), StatusCodes.Status200OK));
        admin.MapDelete("/libraries/{id:int}", async (int id, LibraryAdminService service, CancellationToken ct) =>
            ToResult(await service.DeleteAsync(id, ct), StatusCodes.Status204NoContent));
        admin.MapPost("/libraries/{id:int}/scan", (int id, ScanAdminService service) =>
            service.Request(id) ? Results.Accepted() : NotFound("Library not found."));
        admin.MapGet("/scans", async (int? libraryId, ScanAdminService service, CancellationToken ct) =>
            TypedResults.Ok(await service.StatusAsync(libraryId, ct)));
        admin.MapPost("/scans", (ScanAdminService service) =>
        {
            service.RequestAll();
            return TypedResults.Accepted((string?)null);
        });
    }

    private static void MapPublicationList(RouteGroupBuilder admin) =>
        admin.MapGet("/publications", async (string? q, int? libraryId, string? status, string? sort, int? skip, int? take, string? author, string? series, PublicationAdminService service, CancellationToken ct) =>
            !PublicationListStatus.IsKnown(status)
                ? Results.Problem("Status must be suggested, edited, not-edited or unavailable.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request")
                : !PublicationListSort.IsKnown(sort)
                    ? Results.Problem("Sort must be title, title-desc, author, added or modified.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request")
                    : Results.Ok(await service.ListAsync(new PublicationListQuery(q, libraryId, status, sort, skip ?? 0, take ?? 50, author, series), ct)));

    private static void MapPublications(RouteGroupBuilder admin)
    {
        MapPublicationList(admin);
        admin.MapGet("/files", async (string? state, int? libraryId, int? skip, int? take, PublicationAdminService service, CancellationToken ct) =>
            FileStates.IsKnown(state)
                ? Results.Ok(await service.FilesAsync(state!, libraryId, skip ?? 0, take ?? 50, ct))
                : TypedResults.Problem("State must be missing, unindexed or stale.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request"));
        admin.MapDelete("/files/missing", async (int? libraryId, HttpContext context, PublicationAdminService service, ScanAdminService scans, IAuditLog audit, CancellationToken ct) =>
        {
            if (await scans.RunningLibraryNameAsync(ct) is { } scanning)
            {
                return ScanRunning(scanning);
            }

            var removed = await service.ClearMissingAsync(null, libraryId, ct);
            await AuditClearedAsync(audit, context, removed, libraryId is { } id ? $"library {id}" : "all libraries", ct);
            return Results.Ok(new { removed });
        });
        admin.MapDelete("/files/{id:int}", async (int id, HttpContext context, PublicationAdminService service, ScanAdminService scans, IAuditLog audit, CancellationToken ct) =>
        {
            if (await scans.RunningLibraryNameAsync(ct) is { } scanning)
            {
                return ScanRunning(scanning);
            }

            var removed = await service.ClearMissingAsync(id, null, ct);
            await AuditClearedAsync(audit, context, removed, $"file {id}", ct);
            return removed == 0
                ? Results.Problem("The file was not found, or it is not missing.", statusCode: StatusCodes.Status404NotFound, title: "Not found")
                : Results.NoContent();
        });
        admin.MapGet("/publications/{id:int}", async (int id, PublicationAdminService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } detail ? Results.Ok(detail) : PublicationNotFound());
        admin.MapPut("/publications/{id:int}/metadata", async (int id, MetadataOverride? request, HttpContext context, MetadataOverrideService service, CancellationToken ct) =>
            request is null ? BodyRequired()
                : !BookRating.IsValid(request.Rating) ? Results.Problem("A rating must be above 0 and at most 5, with a positive count and a source of up to 64 characters.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid rating")
                : OkOrNotFound(await service.SetAsync(id, request, UserName(context), ct)));
        admin.MapDelete("/publications/{id:int}/metadata", async (int id, HttpContext context, MetadataOverrideService service, CancellationToken ct) =>
            OkOrNotFound(await service.ClearAsync(id, UserName(context), ct)));
        admin.MapGet("/publications/{id:int}/metadata/history", async (int id, MetadataOverrideService service, CancellationToken ct) =>
            OkOrNotFound(await service.HistoryAsync(id, ct)));
        admin.MapPost("/publications/{id:int}/metadata/history/{editId:long}/rollback", async (int id, long editId, HttpContext context, MetadataOverrideService service, CancellationToken ct) =>
            OkOrNotFound(await service.RollbackAsync(id, editId, UserName(context), ct)));
        admin.MapGet("/publications/{id:int}/cover", async (int id, CoverStore covers, CancellationToken ct) =>
            (await covers.OpenAsync(id, CoverStore.ThumbnailRel(512), ct) ?? await covers.OpenAsync(id, CoverStore.FullRel, ct)) is { } image
                ? Results.File(image.FilePath, image.MediaType)
                : PublicationNotFound());
        admin.MapPut("/publications/{id:int}/cover", SetCoverAsync);
        admin.MapDelete("/publications/{id:int}/cover", async (int id, PublicationAdminService service, CancellationToken ct) =>
            CoverResult(await service.ResetCoverAsync(id, ct)));
    }

    private static void MapSystem(RouteGroupBuilder admin)
    {
        admin.MapGet("/health", async (SystemAdminService service, CancellationToken ct) => TypedResults.Ok(await service.HealthAsync(ct)));
        admin.MapGet("/settings", async (SystemAdminService service, CancellationToken ct) => TypedResults.Ok(await service.SettingsAsync(ct)));
        admin.MapPut("/settings", async (SettingsRequest? request, HttpContext context, SystemAdminService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ValueResult(await service.UpdateSettingsAsync(request, AuditActor.From(context), ct)));
        admin.MapGet("/logs", (string? level, int? limit, LogBuffer logs) =>
            TypedResults.Ok(logs.Read(level, Math.Clamp(limit ?? LogBuffer.Capacity, 1, LogBuffer.Capacity))));
        admin.MapGet("/update", async (UpdateChecker checker, CancellationToken ct) => TypedResults.Ok(await checker.GetAsync(false, ct)));
        admin.MapGet("/update/notes", (UpdateChecker checker, ReleaseNotes notes) =>
            TypedResults.Ok(new VersionNotes(checker.CurrentVersion, notes.For(checker.CurrentVersion))));
        admin.MapPost("/update/check", async (UpdateChecker checker, CancellationToken ct) => TypedResults.Ok(await checker.GetAsync(true, ct)));
    }

    private static IResult ScanRunning(string library) =>
        Results.Problem($"A scan of {library} is running. Missing files can be removed when it finishes.", statusCode: StatusCodes.Status409Conflict, title: "Scan running");

    private static async Task AuditClearedAsync(IAuditLog audit, HttpContext context, int removed, string scope, CancellationToken ct)
    {
        if (removed > 0)
        {
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.MissingFilesCleared, AuditActor.From(context), $"Cleared {removed} missing file record(s) from {scope}."), ct);
        }
    }

    private static async Task<IResult> SetCoverAsync(int id, HttpRequest request, PublicationAdminService service, CancellationToken ct)
    {
        if (request.ContentLength is > MaxCoverBytes)
        {
            return TypedResults.Problem("The image is too large.", statusCode: StatusCodes.Status413PayloadTooLarge, title: "Payload too large");
        }

        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, ct);
        if (buffer.Length is 0 or > MaxCoverBytes)
        {
            return TypedResults.Problem("An image of up to 10 MB is required.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request");
        }

        return CoverResult(await service.SetCoverAsync(id, buffer.ToArray(), ct));
    }

    private static IResult CoverResult(CoverUpdateResult result) => result switch
    {
        CoverUpdateResult.Updated => Results.NoContent(),
        CoverUpdateResult.NotFound => PublicationNotFound(),
        _ => TypedResults.Problem("The file is not a supported image.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request"),
    };

    private static IResult ToResult<T>(AdminResult<T> result, int successStatus)
    {
        if (!result.Succeeded)
        {
            var extensions = result.Errors is null ? null : new Dictionary<string, object?> { ["errors"] = result.Errors };
            return TypedResults.Problem(result.Error, statusCode: result.StatusCode, extensions: extensions);
        }

        return successStatus switch
        {
            StatusCodes.Status204NoContent => Results.NoContent(),
            StatusCodes.Status201Created => Results.Json(new { id = result.Value }, statusCode: StatusCodes.Status201Created),
            _ => Results.Ok(new { id = result.Value }),
        };
    }

    private static IResult ValueResult<T>(AdminResult<T> result)
    {
        if (result.Succeeded)
        {
            return Results.Ok(result.Value);
        }

        var extensions = result.Errors is null ? null : new Dictionary<string, object?> { ["errors"] = result.Errors };
        return TypedResults.Problem(result.Error, statusCode: result.StatusCode, extensions: extensions);
    }

    private static IResult OkOrNotFound<T>(T? value) where T : class => value is null ? PublicationNotFound() : Results.Ok(value);

    private static ProblemHttpResult PublicationNotFound() => NotFound("Publication not found.");

    private static ProblemHttpResult NotFound(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status404NotFound, title: "Not found");

    private static ProblemHttpResult BodyRequired() =>
        TypedResults.Problem("A request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request");

    private static string? UserName(HttpContext context) => context.User.FindFirstValue(ClaimTypes.Name);
}
