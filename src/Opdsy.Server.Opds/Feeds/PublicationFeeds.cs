using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Models;

namespace Opdsy.Server.Opds.Feeds;

internal sealed class PublicationFeeds(CatalogueQueries queries, IOptions<OpdsOptions> options, FeedSummaryCache summaries)
{
    public const string RecentTitle = "Recently added";
    public const string ContinueReadingTitle = "Continue reading";

    public const string FinishedTitle = "Finished";

    public const string FavouritesTitle = "Favourites";

    public async Task<IResult> LibraryAsync(HttpContext context, int id, CancellationToken cancellationToken)
    {
        var name = await queries.Libraries().Where(l => l.Id == id).Select(l => l.Name).FirstOrDefaultAsync(cancellationToken);
        if (name is null)
        {
            return await queries.LibraryExistsAsync(id, cancellationToken)
                ? queries.Scope.Denied()
                : Problems.NotFound("The library does not exist.");
        }

        var publications = queries.Visible().Where(p => p.Files.Any(f => f.LibraryId == id && !f.IsMissing));
        return await ListAsync(context, Browse(name, publications), cancellationToken);
    }

    public async Task<IResult> ContributorAsync(HttpContext context, int id, CancellationToken cancellationToken)
    {
        var name = await queries.Contributors().Where(c => c.Id == id).Select(c => c.Name).FirstOrDefaultAsync(cancellationToken);
        if (name is null)
        {
            return Problems.NotFound("The contributor does not exist.");
        }

        var publications = queries.Visible().Where(p => p.Contributors.Any(c => c.ContributorId == id));
        var files = queries.AuthorFiles();
        var listed = publications.Where(p => files.Any(f => f.PublicationId == p.Id));
        if (await listed.AnyAsync(cancellationToken))
        {
            publications = listed;
        }

        return await ListAsync(context, Browse(name, publications), cancellationToken);
    }

    public async Task<IResult> TagAsync(HttpContext context, int id, CancellationToken cancellationToken)
    {
        var name = await queries.Tags().Where(t => t.Id == id).Select(t => t.Name).FirstOrDefaultAsync(cancellationToken);
        if (name is null)
        {
            return Problems.NotFound("The tag does not exist.");
        }

        var publications = queries.Visible().Where(p => p.Tags.Any(t => t.Id == id));
        return await ListAsync(context, Browse(name, publications), cancellationToken);
    }

    public async Task<IResult> LanguageAsync(HttpContext context, string code, CancellationToken cancellationToken)
    {
        var publications = queries.Visible().Where(p => p.Language == code);
        if (!await publications.AnyAsync(cancellationToken))
        {
            return Problems.NotFound("No publications use this language.");
        }

        return await ListAsync(context, Browse(PublicationMapper.LanguageTitle(code), publications) with { LanguageFacet = false }, cancellationToken);
    }

    public async Task<IResult> SeriesAsync(HttpContext context, int id, CancellationToken cancellationToken)
    {
        var name = await queries.AllSeries().Where(s => s.Id == id).Select(s => s.Name).FirstOrDefaultAsync(cancellationToken);
        if (name is null)
        {
            return Problems.NotFound("The series does not exist.");
        }

        var publications = queries.Visible().Where(p => p.SeriesId == id);
        var feed = new FeedDefinition(name, publications, FeedSort.Position, FeedDefinition.SeriesSorts) { SeriesFacet = false };
        return await ListAsync(context, feed, cancellationToken);
    }

    public async Task<IResult> CollectionAsync(HttpContext context, int id, CancellationToken cancellationToken)
    {
        var name = await queries.ReachableCollections().Where(c => c.Id == id).Select(c => c.Name).FirstOrDefaultAsync(cancellationToken);
        if (name is null)
        {
            return Problems.NotFound("The collection does not exist.");
        }

        var publications = queries.Visible().Where(p => p.CollectionItems.Any(i => i.CollectionId == id));
        var feed = new FeedDefinition(name, publications, FeedSort.Collection, FeedDefinition.CollectionSorts) { CollectionId = id };
        return await ListAsync(context, feed, cancellationToken);
    }

    public Task<IResult> RecentAsync(HttpContext context, CancellationToken cancellationToken) =>
        ListAsync(context, new FeedDefinition(RecentTitle, queries.Visible(), FeedSort.Added, FeedDefinition.BrowseSorts), cancellationToken);

    public Task<IResult> ReadingAsync(HttpContext context, CancellationToken cancellationToken) =>
        queries.Scope.UserId is null
            ? Task.FromResult<IResult>(TypedResults.Challenge())
            : ListAsync(context, new FeedDefinition(ContinueReadingTitle, queries.InProgress(), FeedSort.LastRead, FeedDefinition.ReadingSorts) { StatusFacet = false, UsesProgress = true }, cancellationToken);

    public Task<IResult> FinishedAsync(HttpContext context, CancellationToken cancellationToken) =>
        queries.Scope.UserId is null
            ? Task.FromResult<IResult>(TypedResults.Challenge())
            : ListAsync(context, new FeedDefinition(FinishedTitle, queries.Finished(), FeedSort.LastRead, FeedDefinition.ReadingSorts) { StatusFacet = false, UsesProgress = true }, cancellationToken);

    public async Task<IResult> FavouritesAsync(HttpContext context, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is null)
        {
            return TypedResults.Challenge();
        }

        var urls = new OpdsUrls(context.Request);
        var folders = (await FolderTree.FavouritesAsync(queries, cancellationToken))
            .Select(f => FeedComposer.Navigation(urls.LibraryFolder(f.LibraryId, f.Path), f.Name, f.Count))
            .ToList();
        return await ListAsync(context, new FeedDefinition(FavouritesTitle, queries.Favourites(), FeedSort.Title, FeedDefinition.BrowseSorts) { UsesProgress = true }, cancellationToken, navigation: folders);
    }

    public Task<IResult> SearchAsync(HttpContext context, CancellationToken cancellationToken) =>
        ListAsync(context, new FeedDefinition("Search results", queries.Visible(), FeedSort.Relevance, FeedDefinition.SearchSorts), cancellationToken, search: true);

    public async Task<IResult> PublicationAsync(HttpContext context, int id, CancellationToken cancellationToken)
    {
        var loaded = await queries.LoadAsync([id], cancellationToken);
        if (loaded.Count == 0 || loaded[0].Files.Count == 0)
        {
            return await queries.PublicationExistsAsync(id, cancellationToken)
                ? queries.Scope.Denied()
                : Problems.NotFound("The publication does not exist.");
        }

        var publication = loaded[0];
        var document = PublicationMapper.Map(publication, new OpdsUrls(context.Request));
        return new OpdsDocumentResult(document, PublicationMapper.Modified(publication));
    }

    internal static FeedDefinition Browse(string title, IQueryable<Publication> publications) =>
        new(title, publications, FeedSort.Title, FeedDefinition.BrowseSorts);

    internal async Task<IResult> ListAsync(HttpContext context, FeedDefinition feed, CancellationToken cancellationToken, bool search = false, IReadOnlyList<OpdsLink>? navigation = null)
    {
        if (Prepare(context.Request.Query, feed, search, out var request, out var query) is { } error)
        {
            return Problems.BadRequest(error);
        }

        var urls = new OpdsUrls(context.Request);
        var summary = await SummaryAsync(context.Request, query, urls, cancellationToken);
        var page = await Pager.ReadAsync(new OrderedListSource(summary.Ids), request, options.Value.PageSize, cancellationToken);
        if (page is null)
        {
            return Problems.NotFound("The requested page does not exist.");
        }

        var modified = await queries.CatalogueModifiedAsync(cancellationToken);
        var publications = await queries.LoadAsync(page.Ids, cancellationToken);
        var result = new OpdsFeed
        {
            Metadata = FeedComposer.PagedMetadata(feed.Title, modified, page),
            Links = FeedComposer.PagedLinks(urls, page, query.Parameters.QueryString()),
            Publications = publications.Count > 0 ? [.. publications.Select(p => PublicationMapper.Map(p, urls))] : null,
            Navigation = page.Page == 1 && navigation is { Count: > 0 } ? [.. navigation] : publications.Count > 0 ? null : FeedComposer.NavigationOrFallback([], urls, "No publications"),
            Facets = await new FacetBuilder(query, urls).CompleteAsync(summary.Facets, summary.StatusAll, page.Total, cancellationToken),
        };
        return FeedComposer.Result(result, modified);
    }

    private Task<FeedSummary> SummaryAsync(HttpRequest request, PublicationQuery query, OpdsUrls urls, CancellationToken cancellationToken) =>
        summaries.GetAsync(request, query, queries.Scope.LibraryIds, queries.Scope.UserId, async ct =>
        {
            var ids = await query.OrderedIdsAsync(ct);
            var (facets, statusAll) = await new FacetBuilder(query, urls).CatalogueAsync(ids.Count, ct);
            return new FeedSummary(ids, facets, statusAll);
        }, cancellationToken);

    private string? Prepare(IQueryCollection parameters, FeedDefinition feed, bool search, out PageRequest request, out PublicationQuery query)
    {
        query = new PublicationQuery(queries, feed, new FeedParameters(null, FeedFilters.None, null), SearchPlan.Everything);
        var pageError = PageRequest.TryParse(parameters, out request);
        var parameterError = FeedParameters.TryParse(parameters, search, out var parsed);
        if ((pageError ?? parameterError) is { } error)
        {
            return error;
        }

        var plan = SearchPlan.Everything;
        if (parsed.Search is { } criteria)
        {
            if (!criteria.HasText && parsed.Filters.Language is null)
            {
                return "A search needs at least one of the query, title, author or language parameters.";
            }

            if (SearchExpression.TryBuild(criteria, out plan) is { } invalid)
            {
                return invalid;
            }
        }

        query = new PublicationQuery(queries, feed, parsed, plan);
        return query.SortIsValid ? null : "The sort parameter is not available for this feed.";
    }
}
