using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Opds.Feeds;

internal sealed record FeedDefinition(string Title, IQueryable<Publication> Scope, FeedSort DefaultSort, IReadOnlyList<FeedSort> Sorts)
{
    public static readonly IReadOnlyList<FeedSort> BrowseSorts = [FeedSort.Title, FeedSort.Added];
    public static readonly IReadOnlyList<FeedSort> SeriesSorts = [FeedSort.Position, FeedSort.Title, FeedSort.Added];
    public static readonly IReadOnlyList<FeedSort> SearchSorts = [FeedSort.Relevance, FeedSort.Title, FeedSort.Added];
    public static readonly IReadOnlyList<FeedSort> ReadingSorts = [FeedSort.LastRead, FeedSort.Title, FeedSort.Added];
    public static readonly IReadOnlyList<FeedSort> CollectionSorts = [FeedSort.Collection, FeedSort.Title, FeedSort.Added];

    public int? CollectionId { get; init; }

    public bool LanguageFacet { get; init; } = true;

    public bool SeriesFacet { get; init; } = true;

    public bool StatusFacet { get; init; } = true;

    public bool UsesProgress { get; init; }
}

internal sealed class PublicationQuery(CatalogueQueries queries, FeedDefinition feed, FeedParameters parameters, SearchPlan plan)
{
    public CatalogueQueries Queries => queries;

    public FeedDefinition Feed => feed;

    public FeedParameters Parameters => parameters;

    public IReadOnlyList<FeedSort> Sorts => plan.Match is null ? [.. feed.Sorts.Where(s => s != FeedSort.Relevance)] : feed.Sorts;

    public FeedSort DefaultSort => Sorts.Contains(feed.DefaultSort) ? feed.DefaultSort : Sorts[0];

    public FeedSort Sort => parameters.Sort ?? DefaultSort;

    public bool SortIsValid => parameters.Sort is null || Sorts.Contains(parameters.Sort.Value);

    public IQueryable<Publication> Filtered(FacetKind? except = null)
    {
        var filters = except is { } kind ? parameters.Filters.Without(kind) : parameters.Filters;
        var source = Searched(feed.Scope);
        source = filters.Format is { } format ? ByFormat(source, format) : source;
        source = filters.Language is { } language ? ByLanguage(source, language) : source;
        source = filters.Series is { } series ? source.Where(p => p.SeriesId == series) : source;
        return filters.Status is { } status ? ByStatus(source, status) : source;
    }

    public bool DependsOnProgress => feed.UsesProgress || parameters.Filters.Status is not null || Sort == FeedSort.LastRead;

    public async Task<IReadOnlyList<int>> OrderedIdsAsync(CancellationToken cancellationToken)
    {
        var filtered = Filtered();
        return Sort switch
        {
            FeedSort.Added => await new KeyedQuerySource(queries.ByAdded(filtered), descending: true).OrderedIdsAsync(cancellationToken),
            FeedSort.LastRead => await new KeyedQuerySource(queries.ByLastRead(filtered), descending: true).OrderedIdsAsync(cancellationToken),
            FeedSort.Position => await CatalogueQueries.SeriesOrderAsync(filtered, cancellationToken),
            FeedSort.Collection when feed.CollectionId is { } collectionId => await queries.CollectionOrderAsync(collectionId, filtered, cancellationToken),
            FeedSort.Relevance when plan.Match is { } match => await queries.RankedAsync(match, filtered, cancellationToken),
            _ => await new KeyedQuerySource(CatalogueQueries.ByTitle(filtered)).OrderedIdsAsync(cancellationToken),
        };
    }

    public IQueryable<Publication> ByStatus(IQueryable<Publication> source, ReadStatus status)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return status == ReadStatus.Unread ? source : source.Where(p => false);
        }

        var progress = queries.Db.ReadingProgress.Where(r => r.UserId == userId);
        return status switch
        {
            ReadStatus.Unread => source.Where(p => !progress.Any(r => r.PublicationId == p.Id)),
            ReadStatus.Read => source.Where(p => progress.Any(r => r.PublicationId == p.Id && r.IsFinished)),
            _ => source.Where(p => progress.Any(r => r.PublicationId == p.Id && !r.IsFinished)),
        };
    }

    private IQueryable<Publication> Searched(IQueryable<Publication> source)
    {
        if (plan.MatchesNothing)
        {
            return source.Where(p => false);
        }

        if (plan.Match is not { } match)
        {
            return source;
        }

        var matches = queries.SearchMatches(match);
        return source.Where(p => matches.Contains(p.Id));
    }

    private IQueryable<Publication> ByFormat(IQueryable<Publication> source, string format)
    {
        var files = queries.VisibleFiles().Where(f => f.MediaType == format);
        return source.Where(p => files.Any(f => f.PublicationId == p.Id));
    }

    internal static bool LanguageMatches(string language, string filter) =>
        string.Equals(language, filter, StringComparison.OrdinalIgnoreCase)
        || language.StartsWith(filter + "-", StringComparison.OrdinalIgnoreCase)
        || language.StartsWith(filter + "_", StringComparison.OrdinalIgnoreCase);

    private static IQueryable<Publication> ByLanguage(IQueryable<Publication> source, string language)
    {
        var escaped = language.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
        var hyphen = escaped + "-%";
        var underscore = escaped + "\\_%";
        return source.Where(p => EF.Functions.Collate(p.Language!, "NOCASE") == language || EF.Functions.Like(p.Language!, hyphen, "\\") || EF.Functions.Like(p.Language!, underscore, "\\"));
    }
}
