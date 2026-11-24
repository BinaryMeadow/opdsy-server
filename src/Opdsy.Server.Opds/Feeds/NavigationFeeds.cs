using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opdsy.Server.Data;
using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Models;

namespace Opdsy.Server.Opds.Feeds;

internal sealed record NavigationEntry(int Id, string Title, int Count);

internal sealed class NavigationFeeds(CatalogueQueries queries, IOptions<OpdsOptions> options, IEnumerable<IRootGroupProvider> groupProviders)
{
    public const string CollectionsTitle = "Collections";

    public async Task<IResult> RootAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var urls = new OpdsUrls(context.Request);
        var modified = await queries.CatalogueModifiedAsync(cancellationToken);
        var navigation = new List<OpdsLink>
        {
            FeedComposer.Navigation(urls.Libraries(), "Libraries", await queries.Libraries().CountAsync(cancellationToken)),
            FeedComposer.Navigation(urls.Folders(), FolderFeeds.FoldersTitle, await queries.Libraries().CountAsync(cancellationToken)),
            FeedComposer.Navigation(urls.Authors(), "Authors", await queries.Authors().CountAsync(cancellationToken)),
            FeedComposer.Navigation(urls.AllSeries(), "Series", await queries.AllSeries().CountAsync(cancellationToken)),
            FeedComposer.Navigation(urls.Tags(), "Tags", await queries.Tags().CountAsync(cancellationToken)),
            FeedComposer.Navigation(urls.Collections(), CollectionsTitle, await queries.Collections().CountAsync(cancellationToken)),
            FeedComposer.Navigation(urls.Languages(), "Languages", (await queries.LanguagesAsync(cancellationToken)).Count),
        };
        if (queries.Scope.UserId is not null)
        {
            var favourites = await queries.Favourites().CountAsync(cancellationToken) + (await FolderTree.FavouritesAsync(queries, cancellationToken)).Count;
            navigation.Add(FeedComposer.Navigation(urls.Favourites(), PublicationFeeds.FavouritesTitle, favourites));
        }

        var feed = new OpdsFeed
        {
            Metadata = new FeedMetadata { Title = options.Value.Title, Modified = HttpCaching.Truncate(modified) },
            Links = [.. FeedComposer.BaseLinks(urls), FeedComposer.Link(urls.AuthenticationDocument(), OpdsUrls.AuthenticationDocumentRel, OpdsUrls.AuthenticationDocumentMediaType)],
            Navigation = navigation,
            Groups = await GroupsAsync(urls, cancellationToken),
        };
        return FeedComposer.Result(feed, modified);
    }

    private async Task<List<OpdsGroup>?> GroupsAsync(OpdsUrls urls, CancellationToken cancellationToken)
    {
        var groups = new List<OpdsGroup>();
        foreach (var provider in groupProviders.OrderBy(p => p.Order))
        {
            if (await provider.BuildAsync(urls, cancellationToken) is { } group)
            {
                groups.Add(group);
            }
        }

        return groups.Count > 0 ? groups : null;
    }

    public async Task<IResult> LibrariesAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var urls = new OpdsUrls(context.Request);
        var rows = await queries.Libraries()
            .Select(l => new
            {
                l.Id,
                l.Name,
                l.Position,
                Count = queries.Db.Publications.Count(p => p.Files.Any(f => f.LibraryId == l.Id && !f.IsMissing)),
            })
            .ToListAsync(cancellationToken);
        var entries = rows
            .OrderBy(r => r.Position).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Id)
            .Select(r => FeedComposer.Navigation(urls.Library(r.Id), r.Name, r.Count))
            .ToList();
        return await ListAsync(urls, "Libraries", entries, cancellationToken);
    }

    public async Task<IResult> LanguagesAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var urls = new OpdsUrls(context.Request);
        var languages = await queries.LanguagesAsync(cancellationToken);
        var entries = languages
            .Select(l => (l.Code, l.Count, Title: PublicationMapper.LanguageTitle(l.Code)))
            .OrderBy(l => l.Title, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.Code, StringComparer.Ordinal)
            .Select(l => FeedComposer.Navigation(urls.Language(l.Code), l.Title, l.Count))
            .ToList();
        return await ListAsync(urls, "Languages", entries, cancellationToken);
    }

    public Task<IResult> AuthorsAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var files = queries.VisibleFiles();
        var rows = queries.Authors().Select(c => new KeyedRow { Id = c.Id, Key = EF.Functions.Collate(c.SortAs ?? c.Name, NaturalCollation.Name) });
        return PagedAsync(context, "Authors", rows, ids => queries.Db.Contributors.AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .Select(c => new NavigationEntry(c.Id, c.Name, c.Publications.Where(pc => files.Any(f => f.PublicationId == pc.PublicationId)).Select(pc => pc.PublicationId).Distinct().Count()))
            .ToListAsync(cancellationToken), (urls, id) => urls.Contributor(id), cancellationToken);
    }

    public Task<IResult> SeriesAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var files = queries.VisibleFiles();
        var rows = queries.AllSeries().Select(s => new KeyedRow { Id = s.Id, Key = EF.Functions.Collate(s.SortAs ?? s.Name, NaturalCollation.Name) });
        return PagedAsync(context, "Series", rows, ids => queries.Db.Series.AsNoTracking()
            .Where(s => ids.Contains(s.Id))
            .Select(s => new NavigationEntry(s.Id, s.Name, s.Publications.Count(p => files.Any(f => f.PublicationId == p.Id))))
            .ToListAsync(cancellationToken), (urls, id) => urls.Series(id), cancellationToken);
    }

    public Task<IResult> TagsAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var files = queries.VisibleFiles();
        var rows = queries.Tags().Select(t => new KeyedRow { Id = t.Id, Key = EF.Functions.Collate(t.Name, NaturalCollation.Name) });
        return PagedAsync(context, "Tags", rows, ids => queries.Db.Tags.AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Select(t => new NavigationEntry(t.Id, t.Name, t.Publications.Count(p => files.Any(f => f.PublicationId == p.Id))))
            .ToListAsync(cancellationToken), (urls, id) => urls.Tag(id), cancellationToken);
    }

    public Task<IResult> CollectionsAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var files = queries.VisibleFiles();
        var rows = queries.Collections().Select(c => new KeyedRow { Id = c.Id, Key = EF.Functions.Collate(c.Name, NaturalCollation.Name) });
        return PagedAsync(context, CollectionsTitle, rows, ids => queries.Db.Collections.AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .Select(c => new NavigationEntry(c.Id, c.Name, c.Items.Count(i => files.Any(f => f.PublicationId == i.PublicationId))))
            .ToListAsync(cancellationToken), (urls, id) => urls.Collection(id), cancellationToken);
    }

    private async Task<IResult> ListAsync(OpdsUrls urls, string title, List<OpdsLink> entries, CancellationToken cancellationToken)
    {
        var modified = await queries.CatalogueModifiedAsync(cancellationToken);
        var feed = new OpdsFeed
        {
            Metadata = new FeedMetadata { Title = title, Modified = HttpCaching.Truncate(modified), NumberOfItems = entries.Count },
            Links = FeedComposer.BaseLinks(urls),
            Navigation = FeedComposer.NavigationOrFallback(entries, urls, "Nothing to browse yet"),
        };
        return FeedComposer.Result(feed, modified);
    }

    private async Task<IResult> PagedAsync(
        HttpContext context,
        string title,
        IQueryable<KeyedRow> rows,
        Func<IReadOnlyList<int>, Task<List<NavigationEntry>>> load,
        Func<OpdsUrls, int, string> href,
        CancellationToken cancellationToken)
    {
        if (PageRequest.TryParse(context.Request.Query, out var request) is { } error)
        {
            return Problems.BadRequest(error);
        }

        var page = await Pager.ReadAsync(new KeyedQuerySource(rows), request, options.Value.PageSize, cancellationToken);
        if (page is null)
        {
            return Problems.NotFound("The requested page does not exist.");
        }

        var urls = new OpdsUrls(context.Request);
        var modified = await queries.CatalogueModifiedAsync(cancellationToken);
        var loaded = (await load(page.Ids)).ToDictionary(e => e.Id);
        var entries = page.Ids.Where(loaded.ContainsKey)
            .Select(id => FeedComposer.Navigation(href(urls, id), loaded[id].Title, loaded[id].Count))
            .ToList();
        var feed = new OpdsFeed
        {
            Metadata = FeedComposer.PagedMetadata(title, modified, page),
            Links = FeedComposer.PagedLinks(urls, page),
            Navigation = FeedComposer.NavigationOrFallback(entries, urls, "Nothing to browse yet"),
        };
        return FeedComposer.Result(feed, modified);
    }
}
