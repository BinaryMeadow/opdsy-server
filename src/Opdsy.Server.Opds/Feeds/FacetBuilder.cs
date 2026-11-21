using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Models;

namespace Opdsy.Server.Opds.Feeds;

internal sealed record FacetOption(string Value, string Title, int Count);

internal sealed class FacetBuilder(PublicationQuery query, OpdsUrls urls)
{
    public const int MaximumSeriesOptions = 25;

    private static readonly Dictionary<string, string> FormatLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["application/epub+zip"] = "EPUB",
        ["application/pdf"] = "PDF",
        ["application/x-mobipocket-ebook"] = "MOBI",
        ["application/vnd.amazon.ebook"] = "AZW3",
        ["application/x-fictionbook+xml"] = "FB2",
        ["application/vnd.comicbook+zip"] = "CBZ",
        ["application/vnd.comicbook-rar"] = "CBR",
        ["application/x-cb7"] = "CB7",
        ["application/x-cbt"] = "CBT",
        ["text/markdown"] = "Markdown",
        ["text/plain"] = "Plain text",
        ["audio/mpeg"] = "MP3 audio",
        ["audio/mp4"] = "MP4 audio",
        ["audio/aac"] = "AAC audio",
        ["audio/flac"] = "FLAC audio",
        ["audio/ogg"] = "Ogg audio",
        ["audio/wav"] = "WAV audio",
    };

    private CatalogueQueries Queries => query.Queries;

    private FeedFilters Filters => query.Parameters.Filters;

    public static string FormatLabel(string mediaType) => FormatLabels.TryGetValue(mediaType, out var label) ? label : mediaType;

    public static string StatusLabel(ReadStatus status) => status switch
    {
        ReadStatus.Unread => "Unread",
        ReadStatus.Reading => "Reading",
        _ => "Read",
    };

    public static string SortLabel(FeedSort sort) => sort switch
    {
        FeedSort.Title => "Title",
        FeedSort.Added => "Recently added",
        FeedSort.Position => "Series order",
        FeedSort.LastRead => "Recently read",
        FeedSort.Collection => "Collection order",
        _ => "Relevance",
    };

    public async Task<(List<OpdsFacet> Facets, int StatusAll)> CatalogueAsync(int total, CancellationToken cancellationToken)
    {
        var facets = new List<OpdsFacet> { await FormatAsync(total, cancellationToken) };
        if (query.Feed.LanguageFacet)
        {
            facets.Add(await LanguageAsync(total, cancellationToken));
        }

        if (query.Feed.SeriesFacet)
        {
            facets.Add(await SeriesAsync(total, cancellationToken));
        }

        var statusAll = query.Feed.StatusFacet ? await CountAsync(FacetKind.Status, total, cancellationToken) : total;
        return (facets, statusAll);
    }

    public async Task<List<OpdsFacet>> CompleteAsync(IReadOnlyList<OpdsFacet> catalogue, int statusAll, int total, CancellationToken cancellationToken)
    {
        var facets = new List<OpdsFacet>(catalogue);
        if (query.Feed.StatusFacet)
        {
            facets.Add(await StatusAsync(statusAll, total, cancellationToken));
        }

        facets.Add(Sort(total));
        return facets;
    }

    private bool IsFiltered(FacetKind kind) => kind switch
    {
        FacetKind.Format => Filters.Format is not null,
        FacetKind.Language => Filters.Language is not null,
        FacetKind.Series => Filters.Series is not null,
        _ => Filters.Status is not null,
    };

    private async Task<int> CountAsync(FacetKind kind, int total, CancellationToken cancellationToken) =>
        IsFiltered(kind) ? await query.Filtered(kind).CountAsync(cancellationToken) : total;

    private async Task<OpdsFacet> FormatAsync(int total, CancellationToken cancellationToken)
    {
        var publications = query.Filtered(FacetKind.Format);
        var rows = await Queries.VisibleFiles()
            .Where(f => publications.Any(p => p.Id == f.PublicationId))
            .Select(f => new { f.MediaType, f.PublicationId })
            .Distinct()
            .GroupBy(x => x.MediaType)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var options = rows.Select(r => new FacetOption(r.Key, FormatLabel(r.Key), r.Count))
            .OrderBy(o => o.Title, StringComparer.OrdinalIgnoreCase).ThenBy(o => o.Value, StringComparer.Ordinal);
        var all = await CountAsync(FacetKind.Format, total, cancellationToken);
        return Group("Format", FacetKind.Format, all, options, Filters.Format, FormatLabel, total);
    }

    private async Task<OpdsFacet> LanguageAsync(int total, CancellationToken cancellationToken)
    {
        var publications = query.Filtered(FacetKind.Language);
        var rows = await publications
            .Where(p => p.Language != null && p.Language != string.Empty)
            .GroupBy(p => p.Language!)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var options = rows.DistinctBy(r => r.Key, StringComparer.OrdinalIgnoreCase)
            .Select(r => new FacetOption(r.Key, PublicationMapper.LanguageTitle(r.Key), rows.Where(o => PublicationQuery.LanguageMatches(o.Key, r.Key)).Sum(o => o.Count)))
            .OrderBy(o => o.Title, StringComparer.OrdinalIgnoreCase).ThenBy(o => o.Value, StringComparer.Ordinal);
        var all = await CountAsync(FacetKind.Language, total, cancellationToken);
        return Group("Language", FacetKind.Language, all, options, Filters.Language, PublicationMapper.LanguageTitle, total);
    }

    private async Task<OpdsFacet> SeriesAsync(int total, CancellationToken cancellationToken)
    {
        var publications = query.Filtered(FacetKind.Series);
        var rows = await publications
            .Where(p => p.SeriesId != null)
            .GroupBy(p => p.SeriesId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var active = Filters.Series;
        var chosen = rows.OrderByDescending(r => r.Count).ThenBy(r => r.Key).Take(MaximumSeriesOptions).Select(r => r.Key).ToHashSet();
        if (active is { } id)
        {
            chosen.Add(id);
        }

        var names = await Queries.Db.Series.AsNoTracking().Where(s => chosen.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        var options = rows.Where(r => names.ContainsKey(r.Key))
            .OrderByDescending(r => r.Count).ThenBy(r => names[r.Key], StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Key)
            .Select(r => new FacetOption(Number(r.Key), names[r.Key], r.Count));
        var all = await CountAsync(FacetKind.Series, total, cancellationToken);
        var label = (string value) => int.TryParse(value, CultureInfo.InvariantCulture, out var key) && names.TryGetValue(key, out var name) ? name : value;
        return Group("Series", FacetKind.Series, all, options, active is { } selected ? Number(selected) : null, label, total);
    }

    private async Task<OpdsFacet> StatusAsync(int all, int total, CancellationToken cancellationToken)
    {
        var reading = 0;
        var read = 0;
        if (Queries.Scope.UserId is { } userId)
        {
            var publications = query.Filtered(FacetKind.Status);
            var counts = await Queries.Db.ReadingProgress.AsNoTracking()
                .Where(r => r.UserId == userId && publications.Any(p => p.Id == r.PublicationId))
                .GroupBy(r => r.IsFinished)
                .Select(g => new { Finished = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);
            read = counts.Where(c => c.Finished).Sum(c => c.Count);
            reading = counts.Where(c => !c.Finished).Sum(c => c.Count);
        }

        FacetOption[] options =
        [
            Status(ReadStatus.Unread, all - reading - read),
            Status(ReadStatus.Reading, reading),
            Status(ReadStatus.Read, read),
        ];
        var active = Filters.Status is { } status ? FeedParameters.Name(status) : null;
        return Group("Read status", FacetKind.Status, all, options, active, value => value, total);
    }

    private OpdsFacet Sort(int total)
    {
        var links = query.Sorts.Select(sort => Link(
            Href(Filters, sort == query.DefaultSort ? null : sort),
            SortLabel(sort),
            total,
            sort == query.Sort)).ToList();
        return new OpdsFacet { Metadata = new FeedMetadata { Title = "Sort by" }, Links = links };
    }

    private OpdsFacet Group(string title, FacetKind kind, int all, IEnumerable<FacetOption> options, string? active, Func<string, string> label, int total)
    {
        var links = new List<OpdsLink> { Link(Href(Filters.Without(kind), query.Parameters.Sort), "All", all, active is null) };
        var matched = false;
        foreach (var option in options)
        {
            var selected = active is not null && string.Equals(option.Value, active, StringComparison.OrdinalIgnoreCase);
            matched |= selected;
            links.Add(Link(Href(With(kind, option.Value), query.Parameters.Sort), option.Title, option.Count, selected));
        }

        if (active is not null && !matched)
        {
            links.Add(Link(Href(Filters, query.Parameters.Sort), label(active), total, true));
        }

        return new OpdsFacet { Metadata = new FeedMetadata { Title = title }, Links = links };
    }

    private FeedFilters With(FacetKind kind, string value) => kind switch
    {
        FacetKind.Format => Filters with { Format = value },
        FacetKind.Language => Filters with { Language = value },
        FacetKind.Series => Filters with { Series = int.Parse(value, CultureInfo.InvariantCulture) },
        _ => Filters with { Status = Enum.Parse<ReadStatus>(value, ignoreCase: true) },
    };

    private string Href(FeedFilters filters, FeedSort? sort)
    {
        var parameters = query.Parameters.QueryString(filters, sort);
        return urls.CurrentPath() + (parameters.Length > 0 ? "?" + parameters : string.Empty);
    }

    private static FacetOption Status(ReadStatus status, int count) => new(FeedParameters.Name(status), StatusLabel(status), count);

    private static OpdsLink Link(string href, string title, int count, bool active) => new()
    {
        Href = href,
        Type = OpdsMediaTypes.Feed,
        Title = title,
        Rel = active ? "self" : null,
        Properties = new LinkProperties { NumberOfItems = count },
    };

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
