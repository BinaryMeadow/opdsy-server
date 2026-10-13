using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Models;

namespace Opdsy.Server.Opds.Feeds;

internal static class FeedComposer
{
    public static OpdsLink Link(string href, string rel, string type = OpdsMediaTypes.Feed) => new() { Href = href, Rel = rel, Type = type };

    public static OpdsLink Navigation(string href, string title, int count) => new()
    {
        Href = href,
        Title = title,
        Type = OpdsMediaTypes.Feed,
        Properties = new LinkProperties { NumberOfItems = count },
    };

    public static List<OpdsLink> BaseLinks(OpdsUrls urls) =>
    [
        Link(urls.Self(), "self"),
        Link(urls.Start(), "start"),
        Search(urls),
    ];

    public static OpdsLink Search(OpdsUrls urls) => new()
    {
        Href = urls.SearchTemplate(),
        Rel = "search",
        Type = OpdsMediaTypes.Feed,
        Title = "Search",
        Templated = true,
    };

    public static List<OpdsLink> PagedLinks(OpdsUrls urls, PageResult page, string query = "")
    {
        var links = BaseLinks(urls);
        var path = urls.CurrentPath() + (query.Length > 0 ? "?" + query : string.Empty);
        var separator = query.Length > 0 ? "&" : "?";
        links.Add(Link(path, "first"));
        links.Add(Link(page.LastPage > 1 ? path + separator + "page=" + OpdsUrls.Number(page.LastPage) : path, "last"));
        if (page.Page > 1 && page.Ids.Count > 0)
        {
            var href = page.Page == 2 ? path : path + separator + "page=" + OpdsUrls.Number(page.Page - 1) + "&before=" + OpdsUrls.Number(page.Ids[0]);
            links.Add(Link(href, "previous"));
        }

        if (page.Page < page.LastPage && page.Ids.Count > 0)
        {
            links.Add(Link(path + separator + "page=" + OpdsUrls.Number(page.Page + 1) + "&after=" + OpdsUrls.Number(page.Ids[^1]), "next"));
        }

        return links;
    }

    public static FeedMetadata PagedMetadata(string title, DateTimeOffset modified, PageResult page) => new()
    {
        Title = title,
        Modified = HttpCaching.Truncate(modified),
        NumberOfItems = page.Total,
        ItemsPerPage = page.PageSize,
        CurrentPage = page.Page,
    };

    public static List<OpdsLink> NavigationOrFallback(List<OpdsLink> navigation, OpdsUrls urls, string emptyTitle) =>
        navigation.Count > 0 ? navigation : [new OpdsLink { Href = urls.Start(), Title = emptyTitle, Type = OpdsMediaTypes.Feed, Rel = "start" }];

    public static OpdsDocumentResult Result(OpdsFeed feed, DateTimeOffset modified) => new(feed, modified);
}
