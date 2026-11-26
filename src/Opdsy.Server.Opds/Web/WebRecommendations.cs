using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Opds.Feeds;

namespace Opdsy.Server.Opds.Web;

public sealed record WebReason(string Kind, string? Name = null);

public sealed record WebRecommendation(WebCard Card, IReadOnlyList<WebReason> Reasons);

internal sealed class WebRecommendations(CatalogueQueries queries, WebLibraryCards cards, TimeProvider time)
{
    public const int Limit = 6;
    public const double GoodRating = 3.9;
    private const int Pool = 200;
    private const int PerAuthor = 2;
    private const double PriorMean = 3.5;
    private const double PriorWeight = 10;
    private const double SeriesBoost = 1.2;
    private const double AuthorBoost = 0.6;
    private const double Rotation = 0.4;

    public async Task<List<WebRecommendation>> GetAsync(CancellationToken cancellationToken)
    {
        var history = await HistoryAsync(cancellationToken);
        var candidates = await CandidatesAsync(history, cancellationToken);
        var day = time.GetUtcNow().UtcDateTime.Date.DayNumber();
        var picks = Pick(candidates.Select(c => Score(c, history, day)).Where(s => s.Reasons.Count > 0));
        var shown = await cards.CardsAsync([.. picks.Select(p => p.Candidate.Id)], cancellationToken);
        var byId = shown.ToDictionary(c => c.Id);
        return [.. picks.Where(p => byId.ContainsKey(p.Candidate.Id)).Select(p => new WebRecommendation(byId[p.Candidate.Id], p.Reasons))];
    }

    private async Task<History> HistoryAsync(CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not int userId)
        {
            return new History([], new Dictionary<int, string>(), new Dictionary<int, string>());
        }

        var progress = queries.Db.ReadingProgress.Where(r => r.UserId == userId);
        var started = await progress.Select(r => r.PublicationId).ToListAsync(cancellationToken);
        var read = queries.Visible().Where(p => progress.Any(r => r.PublicationId == p.Id));
        var series = await read.Where(p => p.Series != null).Select(p => new { p.Series!.Id, p.Series.Name }).Distinct().ToListAsync(cancellationToken);
        var finished = queries.Finished();
        var authors = await finished.SelectMany(p => p.Contributors).Where(c => c.Role == "author" && c.Contributor != null)
            .Select(c => new { c.ContributorId, c.Contributor!.Name }).Distinct().ToListAsync(cancellationToken);
        return new History([.. started], series.ToDictionary(s => s.Id, s => s.Name), authors.ToDictionary(a => a.ContributorId, a => a.Name));
    }

    private async Task<List<Candidate>> CandidatesAsync(History history, CancellationToken cancellationToken)
    {
        var started = history.Started.ToList();
        var seriesIds = history.Series.Keys.ToList();
        var authorIds = history.Authors.Keys.ToList();
        var unread = queries.Visible().Where(p => !started.Contains(p.Id));
        var rated = unread.Where(p => p.Rating >= GoodRating).OrderByDescending(p => p.Rating).ThenByDescending(p => p.RatingCount).Take(Pool);
        var inSeries = unread.Where(p => p.SeriesId != null && seriesIds.Contains(p.SeriesId.Value)).OrderBy(p => p.SeriesPosition).Take(Pool);
        var byAuthor = unread.Where(p => p.Contributors.Any(c => c.Role == "author" && authorIds.Contains(c.ContributorId))).Take(Pool);
        var ids = new HashSet<int>();
        foreach (var source in new[] { rated, inSeries, byAuthor })
        {
            ids.UnionWith(await source.Select(p => p.Id).ToListAsync(cancellationToken));
        }

        var rows = await queries.Db.Publications.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new Candidate(p.Id, p.Rating, p.RatingCount, p.SeriesId, p.SeriesPosition, p.Contributors.Where(c => c.Role == "author").Select(c => c.ContributorId).ToList()))
            .ToListAsync(cancellationToken);
        return [.. rows.Where(c => c.SeriesId is not int series || !seriesIds.Contains(series) || IsNextInSeries(c, rows))];
    }

    private static bool IsNextInSeries(Candidate candidate, List<Candidate> rows) =>
        !rows.Any(r => r.SeriesId == candidate.SeriesId && Position(r) < Position(candidate));

    private static decimal Position(Candidate candidate) => candidate.SeriesPosition ?? decimal.MaxValue;

    private static Scored Score(Candidate candidate, History history, int day)
    {
        var reasons = new List<WebReason>();
        var score = 0d;
        if (candidate.SeriesId is int series && history.Series.TryGetValue(series, out var seriesName))
        {
            reasons.Add(new WebReason("series", seriesName));
            score += SeriesBoost;
        }

        var author = candidate.Authors.FirstOrDefault(history.Authors.ContainsKey);
        if (author != 0)
        {
            reasons.Add(new WebReason("author", history.Authors[author]));
            score += AuthorBoost;
        }

        var weighted = Weighted(candidate);
        if (candidate.Rating is not null && weighted >= GoodRating)
        {
            reasons.Add(new WebReason("rating"));
        }

        score += weighted + (Rotation * Jitter(day, candidate.Id));
        return new Scored(candidate, reasons, score);
    }

    private static double Weighted(Candidate candidate)
    {
        if (candidate.Rating is not double rating)
        {
            return PriorMean;
        }

        if (candidate.RatingCount is not int votes)
        {
            return rating;
        }

        return ((PriorWeight * PriorMean) + (rating * votes)) / (PriorWeight + votes);
    }

    private static double Jitter(int day, int id)
    {
        var hash = unchecked((uint)((day * 397) ^ id) * 2654435761u);
        return (hash % 1000) / 1000d;
    }

    private static List<Scored> Pick(IEnumerable<Scored> scored)
    {
        var picks = new List<Scored>();
        var series = new HashSet<int>();
        var authors = new Dictionary<int, int>();
        foreach (var item in scored.OrderByDescending(s => s.Score).ThenBy(s => s.Candidate.Id))
        {
            var candidate = item.Candidate;
            if ((candidate.SeriesId is int id && series.Contains(id)) || candidate.Authors.Any(a => authors.GetValueOrDefault(a) >= PerAuthor))
            {
                continue;
            }

            picks.Add(item);
            if (candidate.SeriesId is int added)
            {
                series.Add(added);
            }

            foreach (var a in candidate.Authors)
            {
                authors[a] = authors.GetValueOrDefault(a) + 1;
            }

            if (picks.Count == Limit)
            {
                break;
            }
        }

        return picks;
    }

    private sealed record History(HashSet<int> Started, Dictionary<int, string> Series, Dictionary<int, string> Authors);

    private sealed record Candidate(int Id, double? Rating, int? RatingCount, int? SeriesId, decimal? SeriesPosition, List<int> Authors);

    private sealed record Scored(Candidate Candidate, List<WebReason> Reasons, double Score);
}

internal static class DayNumbers
{
    public static int DayNumber(this DateTime date) => DateOnly.FromDateTime(date).DayNumber;
}
