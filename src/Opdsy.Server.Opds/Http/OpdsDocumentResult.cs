using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Opdsy.Server.Opds.Atom;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Models;

namespace Opdsy.Server.Opds.Http;

internal sealed class OpdsDocumentResult : IResult
{
    private readonly OpdsFeed? feed;
    private readonly OpdsPublication? publication;
    private readonly DateTimeOffset modified;

    public OpdsDocumentResult(OpdsFeed feed, DateTimeOffset modified)
    {
        this.feed = feed;
        this.modified = modified;
    }

    public OpdsDocumentResult(OpdsPublication publication, DateTimeOffset modified)
    {
        this.publication = publication;
        this.modified = modified;
    }

    public static bool IsAtom(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<AtomEndpointMetadata>() is not null;

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var urls = new OpdsUrls(httpContext.Request);
        var result = IsAtom(httpContext)
            ? await AtomAsync(httpContext, urls)
            : Json(urls);
        await result.ExecuteAsync(httpContext);
    }

    private OpdsJsonResult Json(OpdsUrls urls)
    {
        if (feed is not null)
        {
            var href = urls.ToAtom(urls.Self()) ?? urls.Self();
            var alternate = new OpdsLink { Href = href, Rel = "alternate", Type = urls.AtomFeedType(href) };
            return new OpdsJsonResult(OpdsJsonContext.Serialise(feed with { Links = [.. feed.Links, alternate] }), OpdsMediaTypes.Feed, modified);
        }

        var entry = new OpdsLink { Href = urls.AtomPublication(publication!.CatalogueId), Rel = "alternate", Type = OpdsMediaTypes.AtomEntry };
        var document = publication with { Links = [.. publication.Links, entry] };
        return new OpdsJsonResult(OpdsJsonContext.Serialise(document), OpdsMediaTypes.Publication, modified);
    }

    private async Task<OpdsJsonResult> AtomAsync(HttpContext context, OpdsUrls urls)
    {
        var services = context.RequestServices;
        var title = services.GetRequiredService<IOptions<OpdsOptions>>().Value.Title;
        var ids = feed is not null
            ? (feed.Publications ?? []).Select(p => p.CatalogueId).ToList()
            : [publication!.CatalogueId];
        var streams = await services.GetRequiredService<PseCatalogue>().LookupAsync(ids, context.RequestAborted);
        var writer = new AtomWriter(urls, title, streams);
        if (feed is not null)
        {
            return new OpdsJsonResult(writer.Feed(feed), urls.AtomFeedType(urls.Self()), modified);
        }

        var latest = streams.Values.Select(s => s.UpdatedAt).Append(modified).Max(d => d ?? modified);
        return new OpdsJsonResult(writer.Entry(publication!), OpdsMediaTypes.AtomEntry, latest);
    }
}
