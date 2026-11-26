namespace Opdsy.Server.Metadata.Online;

public sealed record MetadataQuery
{
    public string? Title { get; init; }
    public IReadOnlyList<string> Authors { get; init; } = [];
    public string? Isbn { get; init; }
    public string? Asin { get; init; }
    public int? Year { get; init; }
    public string? Series { get; init; }
    public decimal? SeriesPosition { get; init; }
    public MediaKinds MediaKind { get; init; } = MediaKinds.Book;
    public string? FreeText { get; init; }
    public string? Language { get; init; }

    public bool HasSearchTerms => !string.IsNullOrWhiteSpace(Title) || !string.IsNullOrWhiteSpace(FreeText);

    public string SearchText => !string.IsNullOrWhiteSpace(FreeText) ? FreeText.Trim() : (Title ?? "").Trim();
}

public sealed record MetadataCandidate
{
    public required string Provider { get; init; }
    public required string CandidateId { get; init; }
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    public IReadOnlyList<string> Authors { get; init; } = [];
    public IReadOnlyList<string> Narrators { get; init; } = [];
    public string? Description { get; init; }
    public string? Publisher { get; init; }
    public DateOnly? Published { get; init; }
    public string? Language { get; init; }
    public string? Series { get; init; }
    public decimal? SeriesPosition { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public string? Isbn13 { get; init; }
    public string? Isbn10 { get; init; }
    public string? Asin { get; init; }
    public int? PageCount { get; init; }
    public BookRating? Rating { get; init; }
    public Uri? CoverUrl { get; init; }
    public Uri? SourceUrl { get; init; }
    public MediaKinds MediaKind { get; init; } = MediaKinds.Book;
    public bool MatchedByIdentifier { get; init; }
}

public sealed record AuthorCandidate
{
    public required string Provider { get; init; }
    public required string AuthorId { get; init; }
    public required string Name { get; init; }
    public string? Biography { get; init; }
    public Uri? PhotoUrl { get; init; }
    public Uri? SourceUrl { get; init; }
}

public sealed record ScoredCandidate(MetadataCandidate Candidate, double Score, ScoreBreakdown Breakdown);

public sealed record ScoreBreakdown(double Title, double? Authors, double? Year, double? Series, double MediaKind, bool Identifier, int Agreement, bool? Language = null);

public static class MetadataFields
{
    public const string Title = "title";
    public const string Subtitle = "subtitle";
    public const string Authors = "authors";
    public const string Description = "description";
    public const string Publisher = "publisher";
    public const string Published = "published";
    public const string Language = "language";
    public const string Series = "series";
    public const string Tags = "tags";
    public const string Rating = "rating";
    public const string Cover = "cover";

    public static IReadOnlyList<string> All { get; } = [Title, Subtitle, Authors, Description, Publisher, Published, Language, Series, Tags, Rating, Cover];

    public static bool IsKnown(string? field) => field is not null && All.Contains(field, StringComparer.Ordinal);
}
