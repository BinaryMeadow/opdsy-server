using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Access;
using Opdsy.Server.Opds.Audiobooks;
using Opdsy.Server.Opds.Endpoints;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Web;

public static class WebLibraryEndpoints
{
    public const string FramePolicyItem = "opdsy.frame-policy";

    public const string EpubResourcePolicy =
        "default-src 'none'; script-src 'none'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; font-src 'self'; media-src 'self'; " +
        "base-uri 'none'; form-action 'none'; frame-ancestors 'self'; sandbox allow-same-origin allow-scripts";

    public const string PdfPolicy = "default-src 'none'; object-src 'self'; img-src 'self' data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'self'";

    private const string ResourceCacheControl = "private, max-age=300";

    public static IServiceCollection AddOpdsyWebLibrary(this IServiceCollection services)
    {
        services.TryAddScoped<WebLibraryFilters>();
        services.TryAddScoped<WebLibraryCards>();
        services.TryAddScoped<WebLibraryService>();
        return services;
    }

    public static RouteGroupBuilder MapOpdsyWebLibrary(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(WebLibraryCards.Root).AddEndpointFilter<CatalogueAccessFilter>().ExcludeFromDescription();
        MapBrowse(group);
        MapReading(group);
        return group;
    }

    private static void MapBrowse(RouteGroupBuilder group)
    {
        group.MapGet("/home", HomeAsync);
        group.MapGet("/libraries", LibrariesAsync);
        group.MapGet("/libraries/{id:int}/folders", FoldersAsync);
        group.MapGet("/publications", PublicationsAsync);
        group.MapGet("/facets", FacetsAsync);
        group.MapGet("/facets/{kind}", FacetSearchAsync);
        group.MapGet("/publications/{id:int}", DetailAsync);
        group.MapGet("/series/{id:int}", SeriesAsync);
        group.MapGet("/authors/{id:int}", AuthorAsync);
        group.MapGet("/authors/{id:int}/photo", AuthorPhotoHandler.GetAsync);
        group.MapGet("/collections", CollectionsAsync);
        group.MapGet("/collections/{id:int}", CollectionAsync);
    }

    private static void MapReading(RouteGroupBuilder group)
    {
        group.MapGet("/publications/{id:int}/images/{rel}", ResourceHandlers.ImageAsync);
        group.MapGet("/publications/{id:int}/files/{fileId:int}", ResourceHandlers.DownloadAsync);
        group.MapGet("/publications/{id:int}/files/{fileId:int}/inline", InlineAsync);
        group.MapGet("/publications/{id:int}/pages", PagesAsync);
        group.MapGet("/publications/{id:int}/pages/{index:int}", PageHandlers.PageAsync);
        group.MapGet("/publications/{id:int}/audiobook", AudiobookAsync);
        group.MapGet("/publications/{id:int}/epub", EpubAsync);
        group.MapGet("/publications/{id:int}/epub/{**path}", EpubResourceAsync);
        group.MapGet("/publications/{id:int}/progression", ProgressionHandlers.GetAsync);
        group.MapPut("/publications/{id:int}/progression", ProgressionHandlers.PutAsync);
        group.MapDelete("/publications/{id:int}/progression", ProgressionHandlers.DeleteAsync);
        UserStateEndpoints.Map(group);
    }

    private static Task<WebHome> HomeAsync(WebLibraryService service, CancellationToken cancellationToken) => service.HomeAsync(cancellationToken);

    private static Task<List<WebLibrarySummary>> LibrariesAsync(WebLibraryService service, CancellationToken cancellationToken) => service.LibrariesAsync(cancellationToken);

    private static Task<IResult> FoldersAsync(int id, string? path, WebLibraryService service, CancellationToken cancellationToken) =>
        service.FoldersAsync(id, path, cancellationToken);

    private static Task<List<WebCollectionSummary>> CollectionsAsync(WebLibraryService service, CancellationToken cancellationToken) => service.CollectionsAsync(cancellationToken);

    private static async Task<IResult> SeriesAsync(int id, int? skip, int? take, WebLibraryService service, CancellationToken cancellationToken)
    {
        if (skip is < 0 || take is < 1 or > WebLibraryFilters.MaximumTake)
        {
            return Problems.BadRequest(WebLibraryFilters.PagingError);
        }

        return await service.SeriesAsync(id, skip ?? 0, take, cancellationToken) is { } series ? Results.Ok(series) : Problems.NotFound("The series does not exist.");
    }

    private static async Task<IResult> PublicationsAsync([AsParameters] WebQuery query, WebLibraryService service, CancellationToken cancellationToken) =>
        WebLibraryFilters.TryParse(query, out var filter) is { } error
            ? Problems.BadRequest(error)
            : Results.Ok(await service.PublicationsAsync(filter, cancellationToken));

    private static async Task<IResult> FacetsAsync([AsParameters] WebQuery query, WebLibraryService service, CancellationToken cancellationToken) =>
        WebLibraryFilters.TryParse(query, out var filter) is { } error
            ? Problems.BadRequest(error)
            : Results.Ok(await service.FacetsAsync(filter, cancellationToken));

    private static async Task<IResult> FacetSearchAsync(string kind, string? term, [AsParameters] WebQuery query, WebLibraryService service, CancellationToken cancellationToken)
    {
        if (WebLibraryFilters.TryParse(query, out var filter) is { } error)
        {
            return Problems.BadRequest(error);
        }

        return await service.FacetSearchAsync(filter, kind, term, cancellationToken) is { } values ? Results.Ok(values) : Problems.NotFound("The filter does not exist.");
    }

    private static async Task<IResult> DetailAsync(int id, WebLibraryService service, CatalogueScope scope, CancellationToken cancellationToken)
    {
        if (await service.DetailAsync(id, cancellationToken) is { } detail)
        {
            return Results.Ok(detail);
        }

        return await service.ExistsElsewhereAsync(id, cancellationToken) ? scope.Denied() : Problems.NotFound("The publication does not exist.");
    }

    private static async Task<IResult> AuthorAsync(int id, int? skip, int? take, WebLibraryService service, CancellationToken cancellationToken)
    {
        if (skip is < 0 || take is < 1 or > WebLibraryFilters.MaximumTake)
        {
            return Problems.BadRequest(WebLibraryFilters.PagingError);
        }

        return await service.AuthorAsync(id, skip ?? 0, take ?? 50, cancellationToken) is { } author ? Results.Ok(author) : Problems.NotFound("The author does not exist.");
    }

    private static async Task<IResult> CollectionAsync(int id, int? skip, int? take, WebLibraryService service, CancellationToken cancellationToken)
    {
        if (skip is < 0 || take is < 1 or > WebLibraryFilters.MaximumTake)
        {
            return Problems.BadRequest(WebLibraryFilters.PagingError);
        }

        return await service.CollectionAsync(id, skip ?? 0, take ?? 50, cancellationToken) is { } collection ? Results.Ok(collection) : Problems.NotFound("The collection does not exist.");
    }

    private static async Task<IResult> InlineAsync(HttpContext context, int id, int fileId, IPublicationFileResolver resolver, CatalogueScope scope, CancellationToken cancellationToken)
    {
        var file = await resolver.ResolveAsync(id, fileId, cancellationToken);
        if (file is not null && !scope.Permits(file.LibraryId))
        {
            return scope.Denied();
        }

        if (file is null || !System.IO.File.Exists(file.FullPath) || !(file.MediaType == OpdsMediaTypes.Pdf || OpdsMediaTypes.IsAudio(file.MediaType)))
        {
            return Problems.NotFound("The file cannot be opened in the browser.");
        }

        context.Response.Headers.CacheControl = ResourceHandlers.DownloadCacheControl;
        context.Response.Headers.ContentDisposition = "inline";
        if (file.MediaType == OpdsMediaTypes.Pdf)
        {
            context.Items[FramePolicyItem] = PdfPolicy;
        }

        return TypedResults.PhysicalFile(file.FullPath, file.MediaType, lastModified: HttpCaching.Truncate(file.LastModified), entityTag: ResourceHandlers.DownloadTag(file), enableRangeProcessing: true);
    }

    private static async Task<IResult> PagesAsync(int id, WebLibraryService service, IPublicationPageSource pages, CatalogueScope scope, CancellationToken cancellationToken)
    {
        var file = await service.FirstFileAsync(id, f => OpdsMediaTypes.IsPaged(f.MediaType), cancellationToken);
        if (file is null)
        {
            return await NotFoundAsync(id, service, scope, "The publication has no pages.", cancellationToken);
        }

        var listed = await pages.ListAsync(file.Id, cancellationToken);
        if (listed is null || listed.Count == 0)
        {
            return Problems.NotFound("The pages of this publication cannot be read.");
        }

        return Results.Ok(new WebPages(
            file.Id,
            file.MediaType,
            file.Publication?.ReadingProgression,
            [.. listed.Select((p, i) => new WebPageItem(i, p.MediaType, p.Width is > 0 ? p.Width : null, p.Height is > 0 ? p.Height : null))]));
    }

    private static async Task<IResult> AudiobookAsync(int id, CatalogueQueries queries, WebLibraryService service, [FromServices] IAudiobookSource source, CancellationToken cancellationToken)
    {
        var publication = (await queries.LoadAsync([id], cancellationToken)).FirstOrDefault();
        var tracks = publication is null ? [] : AudiobookManifests.Tracks(publication.Files);
        if (tracks.Count == 0)
        {
            return await NotFoundAsync(id, service, queries.Scope, "The publication is not an audiobook.", cancellationToken);
        }

        var chapters = await source.ChaptersAsync(id, cancellationToken);
        return Results.Ok(new WebAudiobook(
            tracks.Sum(t => t.Duration),
            [.. tracks.Select(t => new WebTrack(t.Index, t.File.Id, t.File.MediaType, t.File.TrackTitle, t.Duration, t.Start))],
            [.. chapters.Select(c => new WebChapter(c.Title, c.Start))]));
    }

    private static async Task<IResult> EpubAsync(int id, WebLibraryService service, IPublicationFileResolver resolver, IEpubContentSource epubs, CatalogueScope scope, CancellationToken cancellationToken)
    {
        var file = await ReflowableFileAsync(id, service, cancellationToken);
        var resolved = file is null ? null : await resolver.ResolveAsync(id, file.Id, cancellationToken);
        if (file is null || resolved is null)
        {
            return await NotFoundAsync(id, service, scope, "The publication has no readable e-book.", cancellationToken);
        }

        var structure = await epubs.StructureAsync(resolved.FullPath, cancellationToken);
        if (structure is null || structure.Spine.Count == 0)
        {
            return Problems.NotFound("The e-book cannot be read.");
        }

        return Results.Ok(new WebEpub(
            file.Id,
            structure.Title,
            structure.Direction,
            [.. structure.Spine.Select((s, i) => new WebEpubSpineItem(i, s.Href, s.MediaType, s.Linear, s.Size))],
            [.. structure.Toc.Select(t => new WebEpubTocEntry(t.Label, t.Href, t.Depth))]));
    }

    private static async Task<IResult> EpubResourceAsync(
        HttpContext context, int id, string? path, WebLibraryService service, IPublicationFileResolver resolver, IEpubContentSource epubs, CatalogueScope scope, CancellationToken cancellationToken)
    {
        var file = await ReflowableFileAsync(id, service, cancellationToken);
        var resolved = file is null ? null : await resolver.ResolveAsync(id, file.Id, cancellationToken);
        if (resolved is null)
        {
            return await NotFoundAsync(id, service, scope, "The publication has no readable e-book.", cancellationToken);
        }

        var resource = string.IsNullOrEmpty(path) ? null : await epubs.ResourceAsync(resolved.FullPath, path, cancellationToken);
        if (resource is null)
        {
            return Problems.NotFound("The resource does not exist.");
        }

        context.Items[FramePolicyItem] = EpubResourcePolicy;
        context.Response.Headers.CacheControl = ResourceCacheControl;
        return TypedResults.Bytes(resource.Content, resource.MediaType);
    }

    private static async Task<LibraryFile?> ReflowableFileAsync(int id, WebLibraryService service, CancellationToken cancellationToken) =>
        await service.FirstFileAsync(id, f => f.MediaType == OpdsMediaTypes.Epub, cancellationToken)
        ?? await service.FirstFileAsync(id, f => OpdsMediaTypes.IsReflowable(f.MediaType, f.RelativePath), cancellationToken);

    private static async Task<IResult> NotFoundAsync(int id, WebLibraryService service, CatalogueScope scope, string detail, CancellationToken cancellationToken) =>
        await service.ExistsElsewhereAsync(id, cancellationToken) ? scope.Denied() : Problems.NotFound(detail);
}
