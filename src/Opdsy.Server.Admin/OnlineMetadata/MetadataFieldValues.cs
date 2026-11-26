using Opdsy.Server.Library.Publications;
using Opdsy.Server.Metadata;
using Opdsy.Server.Metadata.Online;

namespace Opdsy.Server.Admin.OnlineMetadata;

internal static class MetadataFieldValues
{
    private const int MaxEditedBy = 64;

    public static string EditedBy(string actor, IReadOnlyCollection<string> providers)
    {
        var value = providers.Count == 0 ? actor : $"{actor} via {string.Join(", ", providers)}";
        return value.Length > MaxEditedBy ? value[..MaxEditedBy] : value;
    }

    public static bool IsEmpty(string field, MetadataCandidate candidate) => field switch
    {
        MetadataFields.Title => string.IsNullOrWhiteSpace(candidate.Title),
        MetadataFields.Subtitle => string.IsNullOrWhiteSpace(candidate.Subtitle),
        MetadataFields.Authors => candidate.Authors.Count == 0,
        MetadataFields.Description => string.IsNullOrWhiteSpace(candidate.Description),
        MetadataFields.Publisher => string.IsNullOrWhiteSpace(candidate.Publisher),
        MetadataFields.Published => candidate.Published is null,
        MetadataFields.Language => string.IsNullOrWhiteSpace(candidate.Language),
        MetadataFields.Series => string.IsNullOrWhiteSpace(candidate.Series),
        MetadataFields.Tags => candidate.Tags.Count == 0,
        MetadataFields.Rating => candidate.Rating is null,
        MetadataFields.Cover => candidate.CoverUrl is null,
        _ => true,
    };

    public static bool IsEmpty(string field, MetadataValues current) => field switch
    {
        MetadataFields.Title => string.IsNullOrWhiteSpace(current.Title),
        MetadataFields.Subtitle => string.IsNullOrWhiteSpace(current.Subtitle),
        MetadataFields.Authors => current.Authors.Count == 0,
        MetadataFields.Description => string.IsNullOrWhiteSpace(current.Description),
        MetadataFields.Publisher => string.IsNullOrWhiteSpace(current.Publisher),
        MetadataFields.Published => current.Published is null,
        MetadataFields.Language => string.IsNullOrWhiteSpace(current.Language),
        MetadataFields.Series => string.IsNullOrWhiteSpace(current.Series),
        MetadataFields.Tags => current.Tags.Count == 0,
        MetadataFields.Rating => current.Rating is null,
        _ => true,
    };

    public static MetadataOverride Merge(MetadataOverride? existing, IReadOnlyDictionary<string, MetadataCandidate> picks)
    {
        var value = existing ?? new MetadataOverride();
        foreach (var (field, c) in picks)
        {
            value = field switch
            {
                MetadataFields.Title => value with { Title = c.Title, SortTitle = null },
                MetadataFields.Subtitle => value with { Subtitle = c.Subtitle },
                MetadataFields.Authors => value with { Authors = c.Authors },
                MetadataFields.Description => value with { Description = c.Description },
                MetadataFields.Publisher => value with { Publisher = c.Publisher },
                MetadataFields.Published => value with { Published = c.Published },
                MetadataFields.Language => value with { Language = c.Language },
                MetadataFields.Series => value with { Series = c.Series, SeriesPosition = c.SeriesPosition },
                MetadataFields.Tags => value with { Tags = c.Tags },
                MetadataFields.Rating => value with { Rating = c.Rating },
                _ => value,
            };
        }

        return value;
    }

    public static MetadataValues Values(BookMetadata metadata) => new(
        metadata.Title,
        metadata.Subtitle,
        [.. metadata.GetAuthors().Select(a => a.Name)],
        metadata.Description,
        metadata.Publisher,
        metadata.Published,
        metadata.Language,
        metadata.Series?.Name,
        metadata.Series?.Position,
        [.. metadata.Subjects.Select(s => s.Name)],
        null,
        metadata.Rating);

    public static MetadataValues Values(MetadataCandidate candidate) => new(
        candidate.Title,
        candidate.Subtitle,
        candidate.Authors,
        candidate.Description,
        candidate.Publisher,
        candidate.Published,
        candidate.Language,
        candidate.Series,
        candidate.SeriesPosition,
        candidate.Tags,
        candidate.CoverUrl,
        candidate.Rating);

    public static MetadataQuery Query(BookMetadata effective, MediaKinds kind, string? defaultLanguage = null) => new()
    {
        Title = effective.Title,
        Authors = [.. effective.GetAuthors().Select(a => a.Name).Take(5)],
        Isbn = Isbn.FromIdentifiers(effective.Identifiers),
        Asin = kind == MediaKinds.Audiobook ? Asin.FromIdentifiers(effective.Identifiers) : null,
        Year = effective.Published?.Year,
        Series = effective.Series?.Name,
        SeriesPosition = effective.Series?.Position,
        MediaKind = kind,
        Language = LanguageMatch.Primary(effective.Language) ?? LanguageMatch.Primary(defaultLanguage),
    };

    public static MediaKinds KindOf(IReadOnlyCollection<string> mediaTypes) =>
        mediaTypes.Any(MediaTypes.IsAudio) ? MediaKinds.Audiobook : mediaTypes.Any(MediaTypes.IsComic) ? MediaKinds.Comic : MediaKinds.Book;

    public static bool Overridden(string field, MetadataOverride? value) => value is not null && field switch
    {
        MetadataFields.Title => value.Title is not null,
        MetadataFields.Subtitle => value.Subtitle is not null,
        MetadataFields.Authors => value.Authors is not null,
        MetadataFields.Description => value.Description is not null,
        MetadataFields.Publisher => value.Publisher is not null,
        MetadataFields.Published => value.Published is not null,
        MetadataFields.Language => value.Language is not null,
        MetadataFields.Series => value.Series is not null || value.SeriesPosition is not null,
        MetadataFields.Tags => value.Tags is not null,
        MetadataFields.Rating => value.Rating is not null,
        _ => false,
    };

    public static bool Same(string field, MetadataCandidate candidate, MetadataValues current) => field switch
    {
        MetadataFields.Title => string.Equals(candidate.Title, current.Title, StringComparison.Ordinal),
        MetadataFields.Subtitle => string.Equals(candidate.Subtitle, current.Subtitle, StringComparison.Ordinal),
        MetadataFields.Authors => candidate.Authors.SequenceEqual(current.Authors, StringComparer.Ordinal),
        MetadataFields.Description => string.Equals(candidate.Description, current.Description, StringComparison.Ordinal),
        MetadataFields.Publisher => string.Equals(candidate.Publisher, current.Publisher, StringComparison.Ordinal),
        MetadataFields.Published => candidate.Published == current.Published,
        MetadataFields.Language => string.Equals(candidate.Language, current.Language, StringComparison.OrdinalIgnoreCase),
        MetadataFields.Series => string.Equals(candidate.Series, current.Series, StringComparison.Ordinal) && candidate.SeriesPosition == current.SeriesPosition,
        MetadataFields.Tags => candidate.Tags.SequenceEqual(current.Tags, StringComparer.Ordinal),
        MetadataFields.Rating => candidate.Rating == current.Rating,
        _ => false,
    };
}
