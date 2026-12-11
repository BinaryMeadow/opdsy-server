using System.Text.RegularExpressions;

namespace Opdsy.Server.Metadata.Online;

public static partial class CandidateScorer
{
    public const double TitleWeight = 0.5;
    public const double AuthorWeight = 0.25;
    public const double YearWeight = 0.1;
    public const double SeriesWeight = 0.1;
    public const double MediaWeight = 0.05;
    public const double AgreementStep = 0.05;
    public const int MaxAgreement = 3;
    public const double LanguagePenalty = 0.75;

    public static ScoredCandidate Score(MetadataQuery query, MetadataCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(candidate);
        var title = TitleScore(query, candidate);
        double? authors = query.Authors.Count == 0 ? null : candidate.Authors.Count == 0 ? 0.5 : TextSimilarity.AuthorOverlap(query.Authors, candidate.Authors);
        var year = YearScore(query.Year, candidate.Published?.Year);
        var series = SeriesScore(query, candidate);
        var media = query.MediaKind == MediaKinds.None || (candidate.MediaKind & query.MediaKind) != 0 ? 1.0 : 0.3;
        var identifier = IdentifierMatches(query, candidate);
        var language = LanguageMatch.Matches(query.Language, candidate);

        var total = (title * TitleWeight) + (media * MediaWeight);
        var weights = TitleWeight + MediaWeight;
        Add(ref total, ref weights, authors, AuthorWeight);
        Add(ref total, ref weights, year, YearWeight);
        Add(ref total, ref weights, series, SeriesWeight);
        var score = total / weights;
        if (identifier)
        {
            score = title >= 0.3 || !query.HasSearchTerms ? 0.9 + (0.1 * Math.Max(title, authors ?? title)) : score + 0.2;
        }
        else if (language == false)
        {
            score *= LanguagePenalty;
        }

        return new ScoredCandidate(candidate, Round(score), new ScoreBreakdown(Round(title), Round(authors), Round(year), Round(series), media, identifier, 0, language));
    }

    public static IReadOnlyList<ScoredCandidate> Rank(MetadataQuery query, IEnumerable<MetadataCandidate> candidates, Func<string, int>? priority = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var scored = candidates.Select(c => Score(query, c)).ToList();
        return [.. ApplyAgreement(scored).OrderByDescending(s => s.Score).ThenBy(s => priority?.Invoke(s.Candidate.Provider) ?? 0).ThenBy(s => s.Candidate.Provider, StringComparer.Ordinal)];
    }

    public static IReadOnlyList<ScoredCandidate> ApplyAgreement(IReadOnlyList<ScoredCandidate> scored)
    {
        ArgumentNullException.ThrowIfNull(scored);
        return [.. scored.Select(s =>
        {
            var agreeing = scored
                .Where(o => !string.Equals(o.Candidate.Provider, s.Candidate.Provider, StringComparison.Ordinal) && Agree(s.Candidate, o.Candidate))
                .Select(o => o.Candidate.Provider)
                .Distinct(StringComparer.Ordinal)
                .Count();
            if (agreeing == 0 || s.Score < 0.5)
            {
                return s;
            }

            var boost = AgreementStep * Math.Min(agreeing, MaxAgreement);
            return s with { Score = Round(Math.Min(1, s.Score + boost)), Breakdown = s.Breakdown with { Agreement = agreeing } };
        })];
    }

    public static bool Agree(MetadataCandidate left, MetadataCandidate right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (SharedIdentifier(left, right))
        {
            return true;
        }

        if (Math.Max(TextSimilarity.Similarity(left.Title, right.Title), TextSimilarity.Similarity(WithoutEdition(left.Title), WithoutEdition(right.Title))) < 0.9)
        {
            return false;
        }

        return left.Authors.Count == 0 || right.Authors.Count == 0 || TextSimilarity.AuthorOverlap(left.Authors, right.Authors) >= 0.8;
    }

    private static bool SharedIdentifier(MetadataCandidate left, MetadataCandidate right) =>
        (left.Isbn13 is not null && left.Isbn13 == right.Isbn13) || (left.Asin is not null && left.Asin == right.Asin);

    private static double TitleScore(MetadataQuery query, MetadataCandidate candidate) => TitleMatch(query.Title ?? query.FreeText, candidate);

    public static bool FindsTitle(string? expected, IEnumerable<MetadataCandidate> candidates) =>
        candidates.Any(c => TitleMatch(expected, c) >= 0.8);

    public static double TitleMatch(string? expected, MetadataCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var full = string.IsNullOrWhiteSpace(candidate.Subtitle) ? candidate.Title : candidate.Title + " " + candidate.Subtitle;
        var plain = Math.Max(TextSimilarity.Similarity(expected, candidate.Title), TextSimilarity.Similarity(expected, full));
        return Math.Max(plain, TextSimilarity.Similarity(WithoutEdition(expected), WithoutEdition(candidate.Title)));
    }

    private static string? WithoutEdition(string? title) =>
        title is null ? null : EditionNoise().Replace(RetailTitle.Clean(title), "").Trim();

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*\b(?:un)?abridged\b[^\)\]]*[\)\]]|\s*[:\-]\s*a novel\b(?=\s*(?:[\(\[]|$))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex EditionNoise();

    private static double? YearScore(int? expected, int? actual)
    {
        if (expected is null || actual is null)
        {
            return null;
        }

        return Math.Abs(expected.Value - actual.Value) switch
        {
            0 => 1,
            1 => 0.7,
            <= 3 => 0.3,
            _ => 0,
        };
    }

    private static double? SeriesScore(MetadataQuery query, MetadataCandidate candidate)
    {
        if (string.IsNullOrWhiteSpace(query.Series) || string.IsNullOrWhiteSpace(candidate.Series))
        {
            return null;
        }

        var name = TextSimilarity.Similarity(query.Series, candidate.Series);
        if (query.SeriesPosition is null || candidate.SeriesPosition is null)
        {
            return name;
        }

        return name * (query.SeriesPosition == candidate.SeriesPosition ? 1 : 0.5);
    }

    private static bool IdentifierMatches(MetadataQuery query, MetadataCandidate candidate) =>
        candidate.MatchedByIdentifier || IsbnMatches(query, candidate) || AsinMatches(query, candidate);

    private static bool IsbnMatches(MetadataQuery query, MetadataCandidate candidate) =>
        query.Isbn is not null && (query.Isbn == candidate.Isbn13 || Isbn.Normalise(candidate.Isbn10) == query.Isbn);

    private static bool AsinMatches(MetadataQuery query, MetadataCandidate candidate) =>
        query.Asin is not null && string.Equals(query.Asin, candidate.Asin, StringComparison.OrdinalIgnoreCase);

    private static void Add(ref double total, ref double weights, double? value, double weight)
    {
        if (value is { } v)
        {
            total += v * weight;
            weights += weight;
        }
    }

    private static double Round(double value) => Math.Round(Math.Clamp(value, 0, 1), 3);

    private static double? Round(double? value) => value is { } v ? Round(v) : null;
}
