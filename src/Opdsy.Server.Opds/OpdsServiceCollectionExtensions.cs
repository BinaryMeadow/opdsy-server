using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Opdsy.Server.Opds.Access;
using Opdsy.Server.Opds.Atom;
using Opdsy.Server.Opds.Endpoints;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds;

public static class OpdsServiceCollectionExtensions
{
    private static readonly string[] ReadMethods = [HttpMethods.Get, HttpMethods.Head];

    public static IServiceCollection AddOpdsyOpds(this IServiceCollection services)
    {
        services.AddOptions<OpdsOptions>().BindConfiguration(OpdsOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.TryAddScoped<ICatalogueAccessPolicy, DenyAllCatalogueAccessPolicy>();
        services.TryAddScoped<CatalogueScope>();
        services.TryAddScoped<CatalogueQueries>();
        services.TryAddScoped<NavigationFeeds>();
        services.TryAddScoped<PublicationFeeds>();
        services.TryAddSingleton<FeedSummaryCache>();
        services.TryAddSingleton<CatalogueModifiedCache>();
        services.TryAddScoped<FolderFeeds>();
        services.TryAddScoped<Progress.ProgressionStore>();
        services.TryAddScoped<PseCatalogue>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRootGroupProvider, ContinueReadingGroup>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRootGroupProvider, RecentlyAddedGroup>());
        return services;
    }

    public static RouteGroupBuilder MapOpdsyOpds(this IEndpointRouteBuilder endpoints, string? searchRateLimitPolicy = null, string? pageRateLimitPolicy = null)
    {
        var group = endpoints.MapGroup(OpdsUrls.Root)
            .AddEndpointFilter<CatalogueAccessFilter>()
            .AddEndpointFilter<ContentNegotiationFilter>();
        MapFeeds(group, atom: false, searchRateLimitPolicy);
        group.MapMethods("/publications/{id:int}", ReadMethods, (HttpContext c, int id, PublicationFeeds f, CancellationToken ct) => f.PublicationAsync(c, id, ct))
            .WithMetadata(new OpdsMediaTypeMetadata(OpdsMediaTypes.Publication));
        group.MapMethods("/publications/{id:int}/files/{fileId:int}", ReadMethods, ResourceHandlers.DownloadAsync);
        group.MapMethods("/publications/{id:int}/images/{rel}", ReadMethods, ResourceHandlers.ImageAsync);
        RateLimited(group.MapMethods("/publications/{id:int}/divina", ReadMethods, PageHandlers.ManifestAsync).WithMetadata(new OpdsMediaTypeMetadata(OpdsMediaTypes.Divina)), pageRateLimitPolicy);
        RateLimited(group.MapMethods("/publications/{id:int}/divina/sample", ReadMethods, PageHandlers.SampleAsync).WithMetadata(new OpdsMediaTypeMetadata(OpdsMediaTypes.Divina)), pageRateLimitPolicy);
        RateLimited(group.MapMethods("/publications/{id:int}/pages/{index:int}", ReadMethods, PageHandlers.PageAsync), pageRateLimitPolicy);
        group.MapMethods("/publications/{id:int}/audiobook", ReadMethods, AudiobookHandlers.ManifestAsync).WithMetadata(new OpdsMediaTypeMetadata(OpdsMediaTypes.Audiobook));
        group.MapMethods("/publications/{id:int}/audiobook/sample", ReadMethods, AudiobookHandlers.SampleAsync).WithMetadata(new OpdsMediaTypeMetadata(OpdsMediaTypes.Audiobook));
        group.MapMethods("/publications/{id:int}/audiobook/sample/tracks/{index:int}", ReadMethods, AudiobookHandlers.SampleTrackAsync);
        group.MapMethods("/publications/{id:int}/audiobook/package", ReadMethods, AudiobookHandlers.PackageAsync).WithMetadata(new OpdsMediaTypeMetadata(OpdsMediaTypes.AudiobookPackage));
        group.MapMethods("/publications/{id:int}/progression", ReadMethods, ProgressionHandlers.GetAsync).WithMetadata(new OpdsMediaTypeMetadata(OpdsMediaTypes.Progression));
        group.MapPut("/publications/{id:int}/progression", ProgressionHandlers.PutAsync).WithMetadata(new OpdsMediaTypeMetadata(OpdsMediaTypes.Progression));
        group.MapDelete("/publications/{id:int}/progression", ProgressionHandlers.DeleteAsync);
        UserStateEndpoints.Map(group);
        MapAtom(endpoints, searchRateLimitPolicy, pageRateLimitPolicy);
        return group;
    }

    private static void MapAtom(IEndpointRouteBuilder endpoints, string? searchRateLimitPolicy, string? pageRateLimitPolicy)
    {
        var atom = endpoints.MapGroup(OpdsUrls.AtomRoot)
            .AddEndpointFilter<CatalogueAccessFilter>()
            .AddEndpointFilter<ContentNegotiationFilter>()
            .WithMetadata(AtomEndpointMetadata.Instance);
        MapFeeds(atom, atom: true, searchRateLimitPolicy);
        atom.MapMethods("/opensearch.xml", ReadMethods, OpenSearchHandlers.DescriptionAsync)
            .WithMetadata(new OpdsMediaTypeMetadata(OpdsMediaTypes.OpenSearchDescription));
        atom.MapMethods("/publications/{id:int}", ReadMethods, (HttpContext c, int id, PublicationFeeds f, CancellationToken ct) => f.PublicationAsync(c, id, ct))
            .WithMetadata(new OpdsMediaTypeMetadata(OpdsMediaTypes.AtomEntry));
        RateLimited(atom.MapMethods("/publications/{id:int}/pse/{pageNumber:int}", ReadMethods, PageHandlers.StreamPageAsync), pageRateLimitPolicy);
    }

    private static void MapFeeds(RouteGroupBuilder group, bool atom, string? searchRateLimitPolicy)
    {
        var navigation = atom ? OpdsMediaTypes.AtomNavigation : OpdsMediaTypes.Feed;
        var acquisition = atom ? OpdsMediaTypes.AtomAcquisition : OpdsMediaTypes.Feed;
        Feed(group, "/", navigation, (HttpContext c, NavigationFeeds f, CancellationToken ct) => f.RootAsync(c, ct));
        Feed(group, "/libraries", navigation, (HttpContext c, NavigationFeeds f, CancellationToken ct) => f.LibrariesAsync(c, ct));
        Feed(group, "/libraries/{id:int}", acquisition, (HttpContext c, int id, PublicationFeeds f, CancellationToken ct) => f.LibraryAsync(c, id, ct));
        Feed(group, "/folders", navigation, (HttpContext c, FolderFeeds f, CancellationToken ct) => f.FoldersAsync(c, ct));
        Feed(group, "/libraries/{id:int}/folders/{**path}", acquisition, (HttpContext c, int id, string? path, FolderFeeds f, CancellationToken ct) => f.FolderAsync(c, id, path, ct));
        Feed(group, "/authors", navigation, (HttpContext c, NavigationFeeds f, CancellationToken ct) => f.AuthorsAsync(c, ct));
        Feed(group, "/contributors/{id:int}", acquisition, (HttpContext c, int id, PublicationFeeds f, CancellationToken ct) => f.ContributorAsync(c, id, ct));
        Feed(group, "/series", navigation, (HttpContext c, NavigationFeeds f, CancellationToken ct) => f.SeriesAsync(c, ct));
        Feed(group, "/series/{id:int}", acquisition, (HttpContext c, int id, PublicationFeeds f, CancellationToken ct) => f.SeriesAsync(c, id, ct));
        Feed(group, "/tags", navigation, (HttpContext c, NavigationFeeds f, CancellationToken ct) => f.TagsAsync(c, ct));
        Feed(group, "/tags/{id:int}", acquisition, (HttpContext c, int id, PublicationFeeds f, CancellationToken ct) => f.TagAsync(c, id, ct));
        Feed(group, "/collections", navigation, (HttpContext c, NavigationFeeds f, CancellationToken ct) => f.CollectionsAsync(c, ct));
        Feed(group, "/collections/{id:int}", acquisition, (HttpContext c, int id, PublicationFeeds f, CancellationToken ct) => f.CollectionAsync(c, id, ct));
        Feed(group, "/languages", navigation, (HttpContext c, NavigationFeeds f, CancellationToken ct) => f.LanguagesAsync(c, ct));
        Feed(group, "/languages/{code}", acquisition, (HttpContext c, string code, PublicationFeeds f, CancellationToken ct) => f.LanguageAsync(c, code, ct));
        Feed(group, "/recent", acquisition, (HttpContext c, PublicationFeeds f, CancellationToken ct) => f.RecentAsync(c, ct));
        Feed(group, "/reading", acquisition, (HttpContext c, PublicationFeeds f, CancellationToken ct) => f.ReadingAsync(c, ct));
        Feed(group, "/finished", acquisition, (HttpContext c, PublicationFeeds f, CancellationToken ct) => f.FinishedAsync(c, ct));
        Feed(group, "/favourites", acquisition, (HttpContext c, PublicationFeeds f, CancellationToken ct) => f.FavouritesAsync(c, ct));
        var search = Feed(group, "/search", acquisition, (HttpContext c, PublicationFeeds f, CancellationToken ct) => f.SearchAsync(c, ct));
        if (searchRateLimitPolicy is not null)
        {
            search.RequireRateLimiting(searchRateLimitPolicy);
        }
    }

    private static void RateLimited(RouteHandlerBuilder builder, string? policy)
    {
        if (policy is not null)
        {
            builder.RequireRateLimiting(policy);
        }
    }

    private static RouteHandlerBuilder Feed(RouteGroupBuilder group, string pattern, string mediaType, Delegate handler) =>
        group.MapMethods(pattern, ReadMethods, handler).WithMetadata(new OpdsMediaTypeMetadata(mediaType));
}
