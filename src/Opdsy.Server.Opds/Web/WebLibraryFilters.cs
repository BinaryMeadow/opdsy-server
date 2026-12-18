using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Feeds;

namespace Opdsy.Server.Opds.Web;

public sealed class WebQuery
{
    public string? Q { get; init; }
    public int? Library { get; init; }
    public string? Format { get; init; }
    public int? Author { get; init; }
    public int? Series { get; init; }
    public int? Tag { get; init; }
    public string? Language { get; init; }
    public string? Status { get; init; }
    public int? Collection { get; init; }
    public bool? Favourite { get; init; }
    public string? Folder { get; init; }
    public bool? Direct { get; init; }
    public string? Sort { get; init; }
    public string? Order { get; init; }
    public int? Skip { get; init; }
    public int? Take { get; init; }
}

internal sealed record WebFilter(SearchPlan Plan, WebQuery Query, ReadStatus? Status, string? Folder = null);

internal sealed class WebLibraryFilters(CatalogueQueries queries)
{
    public const int MaximumTake = 200;

    public static readonly string PagingError = $"skip must be zero or more and take must be between 1 and {MaximumTake}.";
    private const int MaximumText = 256;

    public static string? TryParse(WebQuery query, out WebFilter filter)
    {
        filter = new WebFilter(SearchPlan.Everything, query, null);
        if (query.Q?.Length > MaximumText || query.Format?.Length > MaximumText || query.Language?.Length > MaximumText)
        {
            return "Parameters must be at most 256 characters.";
        }

        if (query.Skip is < 0 || query.Take is < 1 or > MaximumTake)
        {
            return PagingError;
        }

        if (ParseFolder(query, out var folder) is { } folderError)
        {
            return folderError;
        }

        ReadStatus? status = null;
        if (!string.IsNullOrEmpty(query.Status))
        {
            if (!Enum.TryParse<ReadStatus>(query.Status, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return "status must be unread, reading or read.";
            }

            status = parsed;
        }

        var plan = SearchPlan.Everything;
        if (!string.IsNullOrWhiteSpace(query.Q) && SearchExpression.TryBuild(new SearchCriteria(query.Q, null, null), out plan) is { } error)
        {
            return error;
        }

        filter = new WebFilter(plan, query, status, folder);
        return null;
    }

    private static string? ParseFolder(WebQuery query, out string? folder)
    {
        folder = null;
        if (query.Folder is null && query.Direct != true)
        {
            return null;
        }

        if (query.Library is null)
        {
            return "folder and direct can only be used together with library.";
        }

        if (query.Folder is null)
        {
            folder = "";
            return null;
        }

        folder = FolderTree.Normalise(query.Folder);
        return folder is null ? "folder is not a valid folder path." : null;
    }

    public IQueryable<Publication> Apply(WebFilter filter)
    {
        var source = Searched(queries.Visible(), filter.Plan);
        source = ByRelations(source, filter.Query);
        if (filter.Query.Library is { } library && filter.Folder is { } folder && (folder.Length > 0 || filter.Query.Direct == true))
        {
            var files = filter.Query.Direct == true
                ? queries.VisibleFiles().Where(f => f.LibraryId == library && f.FolderPath == folder)
                : FolderTree.Within(queries.VisibleFiles(), library, folder);
            source = source.Where(p => files.Any(f => f.PublicationId == p.Id));
        }

        source = string.IsNullOrEmpty(filter.Query.Language) ? source : ByLanguage(source, filter.Query.Language);
        source = filter.Query.Favourite == true ? ByFavourite(source) : source;
        return filter.Status is { } status ? ByStatus(source, status) : source;
    }

    private IQueryable<Publication> ByRelations(IQueryable<Publication> source, WebQuery query)
    {
        if (query.Library is { } library)
        {
            var files = queries.VisibleFiles().Where(f => f.LibraryId == library);
            source = source.Where(p => files.Any(f => f.PublicationId == p.Id));
        }

        if (!string.IsNullOrEmpty(query.Format))
        {
            var files = queries.VisibleFiles().Where(f => f.MediaType == query.Format);
            source = source.Where(p => files.Any(f => f.PublicationId == p.Id));
        }

        source = query.Author is { } author ? source.Where(p => p.Contributors.Any(c => c.ContributorId == author)) : source;
        source = query.Series is { } series ? source.Where(p => p.SeriesId == series) : source;
        source = query.Tag is { } tag ? source.Where(p => p.Tags.Any(t => t.Id == tag)) : source;
        if (query.Collection is not { } collection)
        {
            return source;
        }

        var owned = queries.OwnCollections().Where(c => c.Id == collection).Select(c => c.Id);
        return source.Where(p => p.CollectionItems.Any(i => owned.Contains(i.CollectionId)));
    }

    private IQueryable<Publication> Searched(IQueryable<Publication> source, SearchPlan plan)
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

    private IQueryable<Publication> ByStatus(IQueryable<Publication> source, ReadStatus status)
    {
        var userId = queries.Scope.UserId ?? 0;
        var progress = queries.Db.ReadingProgress.Where(r => r.UserId == userId);
        return status switch
        {
            ReadStatus.Unread => source.Where(p => !progress.Any(r => r.PublicationId == p.Id)),
            ReadStatus.Read => source.Where(p => progress.Any(r => r.PublicationId == p.Id && r.IsFinished)),
            _ => source.Where(p => progress.Any(r => r.PublicationId == p.Id && !r.IsFinished)),
        };
    }

    private IQueryable<Publication> ByFavourite(IQueryable<Publication> source)
    {
        var userId = queries.Scope.UserId ?? 0;
        var favourites = queries.Db.Favourites.Where(f => f.UserId == userId);
        return source.Where(p => favourites.Any(f => f.PublicationId == p.Id));
    }

    internal static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    private static IQueryable<Publication> ByLanguage(IQueryable<Publication> source, string language)
    {
        var escaped = EscapeLike(language);
        var hyphen = escaped + "-%";
        var underscore = escaped + "\\_%";
        return source.Where(p => EF.Functions.Collate(p.Language!, "NOCASE") == language || EF.Functions.Like(p.Language!, hyphen, "\\") || EF.Functions.Like(p.Language!, underscore, "\\"));
    }

    public async Task<WebPage<int>> OrderAsync(IQueryable<Publication> source, WebFilter filter, CancellationToken cancellationToken)
    {
        var skip = filter.Query.Skip ?? 0;
        var take = filter.Query.Take ?? 50;
        var sort = (filter.Query.Sort ?? (filter.Plan.Match is null ? "title" : "relevance")).ToLowerInvariant();
        var descending = string.Equals(filter.Query.Order, "desc", StringComparison.OrdinalIgnoreCase)
            || (filter.Query.Order is null && sort is "added" or "published" or "rating");
        if (sort is "series" or "relevance")
        {
            var ordered = sort == "relevance" && filter.Plan.Match is { } match
                ? await queries.RankedAsync(match, source, cancellationToken)
                : await SeriesOrderAsync(source, cancellationToken);
            if (descending)
            {
                ordered.Reverse();
            }

            return new WebPage<int>(ordered.Count, skip, take, [.. ordered.Skip(skip).Take(take)]);
        }

        var rows = sort switch
        {
            "added" => queries.ByAdded(source),
            "published" => ByPublished(source),
            "rating" => ByRating(source),
            "author" => ByAuthor(source),
            _ => CatalogueQueries.ByTitle(source),
        };
        var keyed = new KeyedQuerySource(rows, descending);
        var total = await keyed.CountAsync(cancellationToken);
        var ids = total <= skip ? [] : await keyed.OffsetAsync(skip, take, cancellationToken);
        return new WebPage<int>(total, skip, take, ids);
    }

    private IQueryable<KeyedRow> ByPublished(IQueryable<Publication> source) =>
        queries.Db.Database.SqlQuery<KeyedRow>($"SELECT Id, COALESCE(Published, '') AS Key FROM Publications").Where(r => source.Any(p => p.Id == r.Id));

    private IQueryable<KeyedRow> ByRating(IQueryable<Publication> source) =>
        queries.Db.Database.SqlQuery<KeyedRow>($"SELECT Id, COALESCE(printf('%05.2f', Rating), '') AS Key FROM Publications").Where(r => source.Any(p => p.Id == r.Id));

    private IQueryable<KeyedRow> ByAuthor(IQueryable<Publication> source) =>
        queries.Db.Database.SqlQuery<KeyedRow>(
            $"""
            SELECT p.Id AS Id, lower(COALESCE((SELECT COALESCE(c.SortAs, c.Name) FROM PublicationContributors pc JOIN Contributors c ON c.Id = pc.ContributorId
            WHERE pc.PublicationId = p.Id AND pc.Role = 'author' ORDER BY pc.Position LIMIT 1), '~') || ' ' || COALESCE(p.SortTitle, p.Title)) AS Key FROM Publications p
            """).Where(r => source.Any(p => p.Id == r.Id));

    private static async Task<List<int>> SeriesOrderAsync(IQueryable<Publication> source, CancellationToken cancellationToken)
    {
        var rows = await source
            .Select(p => new { p.Id, Series = p.Series == null ? null : p.Series.SortAs ?? p.Series.Name, p.SeriesPosition, Title = p.SortTitle ?? p.Title })
            .ToListAsync(cancellationToken);
        return [.. rows
            .OrderBy(r => r.Series is null)
            .ThenBy(r => r.Series, NaturalCollation.Comparer)
            .ThenBy(r => r.SeriesPosition is null)
            .ThenBy(r => r.SeriesPosition)
            .ThenBy(r => r.Title, NaturalCollation.Comparer)
            .ThenBy(r => r.Id)
            .Select(r => r.Id)];
    }

    internal static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
