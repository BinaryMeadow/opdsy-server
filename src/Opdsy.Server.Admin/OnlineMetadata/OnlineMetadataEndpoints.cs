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
        MapContributors(admin);
        admin.MapPost("/libraries/{id:int}/imports/{batchId}/matches", async (int id, string batchId, int? limit, ImportMatchService service, CancellationToken ct) =>
            ToResult(await service.MatchAsync(id, batchId, limit, ct)));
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
