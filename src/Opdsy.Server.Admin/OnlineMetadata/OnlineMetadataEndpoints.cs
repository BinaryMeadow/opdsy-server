using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Opdsy.Server.Auth.Users;
using static Opdsy.Server.Admin.Collections.CollectionEndpoints;

namespace Opdsy.Server.Admin.OnlineMetadata;

internal static class OnlineMetadataEndpoints
{
    public static void Map(RouteGroupBuilder admin)
    {
        MapSettings(admin);
        MapPublications(admin);
        MapJobs(admin);
        MapSuggestions(admin);
        MapContributors(admin);
    }

    private static void MapSuggestions(RouteGroupBuilder admin)
    {
        admin.MapGet("/metadata/suggestions/scan", (MetadataSuggestionScanner scanner) => TypedResults.Ok(scanner.Status()));
        admin.MapPost("/metadata/suggestions/scan", async (SuggestionScanRequest? request, HttpContext context, MetadataSuggestionScanner scanner, CancellationToken ct) =>
        {
            var result = await scanner.QueueAsync(request ?? new SuggestionScanRequest(null), AuditActor.From(context), ct);
            return result.Succeeded ? Results.Accepted("/api/admin/metadata/suggestions/scan", result.Value) : Problem(result);
        });
        admin.MapPost("/metadata/suggestions/scan/cancel", (MetadataSuggestionScanner scanner) =>
            scanner.Cancel() ? Results.Accepted() : NotFound("No suggestion scan is running."));
        admin.MapGet("/metadata/suggestions", async (int? libraryId, double? minScore, string? status, int? skip, int? take, MetadataSuggestionService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ListAsync(libraryId, minScore, status, skip, take, ct)));
        admin.MapPost("/metadata/suggestions/{id:int}/apply", async (int id, MetadataSuggestionApplyRequest? request, HttpContext context, MetadataSuggestionService service, CancellationToken ct) =>
            ToResult(await service.ApplyAsync(id, request ?? new MetadataSuggestionApplyRequest(null, null), AuditActor.From(context), ct)));
        admin.MapGet("/metadata/suggestions/{id:int}/cover", async (int id, HttpContext context, MetadataSuggestionService service, CancellationToken ct) =>
        {
            if (await service.CoverAsync(id, ct) is not { } image)
            {
                return NotFound("The suggestion has no cover.");
            }

            context.Response.Headers.CacheControl = "private, max-age=1800";
            return Results.File(image.Data, image.MediaType);
        });
        admin.MapPost("/metadata/suggestions/{id:int}/dismiss", async (int id, HttpContext context, MetadataSuggestionService service, CancellationToken ct) =>
        {
            var result = await service.DismissAsync(id, AuditActor.From(context), ct);
            return result.Succeeded ? Results.NoContent() : Problem(result);
        });
        admin.MapPost("/metadata/suggestions/apply", async (MetadataSuggestionBulkRequest? request, HttpContext context, MetadataSuggestionService service, CancellationToken ct) =>
            ToResult(await service.ApplyAllAsync(request ?? new MetadataSuggestionBulkRequest(null, null, null), AuditActor.From(context), ct)));
    }

    private static void MapSettings(RouteGroupBuilder admin)
    {
        admin.MapGet("/metadata/settings", async (OnlineMetadataSettingsService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ViewAsync(ct)));
        admin.MapPut("/metadata/settings", async (OnlineMetadataSettingsRequest? request, HttpContext context, OnlineMetadataSettingsService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.UpdateAsync(request, AuditActor.From(context), ct)));
        admin.MapPost("/metadata/providers/{provider}/test", async (string provider, OnlineMetadataClient client, CancellationToken ct) =>
            await client.TestAsync(provider, ct) is { } result ? Results.Ok(result) : NotFound("Unknown metadata provider."));
        admin.MapDelete("/metadata/cache", async (MetadataCacheStore store, OnlineMetadataClient client, CancellationToken ct) =>
        {
            client.Cache.Clear();
            return TypedResults.Ok(new { removed = await store.ClearAsync(ct) });
        });
    }

    private static void MapPublications(RouteGroupBuilder admin)
    {
        admin.MapPost("/publications/{id:int}/metadata/search", async (int id, MetadataSearchRequest? request, MetadataLookupService service, CancellationToken ct) =>
            ToResult(await service.SearchAsync(id, request, ct)));
        admin.MapPost("/publications/{id:int}/metadata/apply", async (int id, MetadataApplyRequest? request, HttpContext context, MetadataLookupService service, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.ApplyAsync(id, request, AuditActor.From(context), ct)));
        admin.MapGet("/publications/{id:int}/metadata/cover", async (int id, string? provider, string? candidate, HttpContext context, MetadataLookupService service, CancellationToken ct) =>
        {
            if (string.IsNullOrEmpty(provider) || string.IsNullOrEmpty(candidate))
            {
                return NotFound("The candidate has no cover.");
            }

            if (await service.CandidateCoverAsync(id, provider, candidate, ct) is not { } image)
            {
                return NotFound("The candidate has no cover.");
            }

            context.Response.Headers.CacheControl = "private, max-age=1800";
            return Results.File(image.Data, image.MediaType);
        });
        admin.MapGet("/publications/{id:int}/metadata/locks", async (int id, MetadataLockService service, CancellationToken ct) =>
            ToResult(await service.GetLocksAsync(id, ct)));
        admin.MapPut("/publications/{id:int}/metadata/locks", async (int id, FieldLocksRequest? request, HttpContext context, MetadataLockService service, TimeProvider time, CancellationToken ct) =>
            request is null ? BodyRequired() : ToResult(await service.SetLocksAsync(id, request, AuditActor.From(context), time.GetUtcNow(), ct)));
    }

    private static void MapJobs(RouteGroupBuilder admin)
    {
        admin.MapGet("/metadata/jobs", (MetadataJobRunner jobs) => TypedResults.Ok(jobs.List()));
        admin.MapPost("/metadata/jobs", async (MetadataJobRequest? request, HttpContext context, MetadataJobRunner jobs, CancellationToken ct) =>
        {
            if (request is null)
            {
                return BodyRequired();
            }

            var result = await jobs.QueueAsync(request, AuditActor.From(context), ct);
            return result.Succeeded ? Results.Accepted($"/api/admin/metadata/jobs/{result.Value!.Id}", result.Value) : Problem(result);
        });
        admin.MapGet("/metadata/jobs/{jobId}", (string jobId, MetadataJobRunner jobs) =>
            jobs.Get(jobId) is { } job ? Results.Ok(job) : NotFound("The metadata job does not exist or has expired."));
        admin.MapPost("/metadata/jobs/{jobId}/cancel", (string jobId, MetadataJobRunner jobs) =>
            jobs.Cancel(jobId) ? Results.Accepted() : NotFound("The metadata job does not exist or has already finished."));
    }

    private static void MapContributors(RouteGroupBuilder admin)
    {
        admin.MapGet("/contributors", async (string? q, int? limit, ContributorMetadataService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ListAsync(q, limit, ct)));
        admin.MapGet("/contributors/{id:int}", async (int id, ContributorMetadataService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } contributor ? Results.Ok(contributor) : NotFound("The contributor does not exist."));
        admin.MapGet("/contributors/{id:int}/photo", async (int id, ContributorMetadataService service, CancellationToken ct) =>
            await service.PhotoAsync(id, ct) is { } photo ? Results.File(photo.Path, photo.MediaType) : NotFound("The contributor has no photo."));
        admin.MapPost("/contributors/{id:int}/metadata/refresh", async (int id, HttpContext context, ContributorMetadataService service, CancellationToken ct) =>
            ToResult(await service.RefreshAsync(id, AuditActor.From(context), ct)));
    }
}
