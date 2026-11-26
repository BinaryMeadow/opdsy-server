using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Opdsy.Server.Opds.Web;

internal static class WebHomeEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/home", HomeAsync);
        group.MapGet("/recommendations", RecommendationsAsync);
    }

    private static Task<WebHome> HomeAsync(WebLibraryService service, CancellationToken cancellationToken) => service.HomeAsync(cancellationToken);

    private static Task<List<WebRecommendation>> RecommendationsAsync(HttpContext context, CancellationToken cancellationToken) =>
        ActivatorUtilities.CreateInstance<WebRecommendations>(context.RequestServices).GetAsync(cancellationToken);
}
