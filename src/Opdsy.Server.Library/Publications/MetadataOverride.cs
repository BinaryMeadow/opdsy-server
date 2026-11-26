using System.Text.Json;
using System.Text.Json.Serialization;
using Opdsy.Server.Metadata;

namespace Opdsy.Server.Library.Publications;

public sealed record MetadataOverride
{
    public string? Title { get; init; }
    public string? SortTitle { get; init; }
    public string? Subtitle { get; init; }
    public IReadOnlyList<string>? Authors { get; init; }
    public string? Language { get; init; }
    public string? Publisher { get; init; }
    public string? Description { get; init; }
    public DateOnly? Published { get; init; }
    public string? Series { get; init; }
    public decimal? SeriesPosition { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public BookRating? Rating { get; init; }
}

public sealed record PublicationMetadataView(BookMetadata Extracted, MetadataOverride? Override, BookMetadata Effective);

public static class EffectiveMetadata
{
    public static BookMetadata Merge(BookMetadata extracted, MetadataOverride? value)
    {
        ArgumentNullException.ThrowIfNull(extracted);
        if (value is null)
        {
            return extracted;
        }

        return extracted with
        {
            Title = value.Title ?? extracted.Title,
            SortTitle = value.SortTitle ?? (value.Title is null ? extracted.SortTitle : null),
            Subtitle = value.Subtitle ?? extracted.Subtitle,
            Contributors = value.Authors is null ? extracted.Contributors : MergeAuthors(extracted, value.Authors),
            Language = value.Language ?? extracted.Language,
            Publisher = value.Publisher ?? extracted.Publisher,
            Description = value.Description ?? extracted.Description,
            Published = value.Published ?? extracted.Published,
            Series = MergeSeries(extracted.Series, value),
            Subjects = value.Tags is null ? extracted.Subjects : [.. value.Tags.Select(t => new BookSubject(t))],
            Rating = value.Rating ?? extracted.Rating,
        };
    }

    private static List<BookContributor> MergeAuthors(BookMetadata extracted, IReadOnlyList<string> authors) =>
    [
        .. authors.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => new BookContributor(a.Trim(), ContributorRoles.Author)),
        .. extracted.Contributors.Where(c => c.Role != ContributorRoles.Author),
    ];

    private static BookSeries? MergeSeries(BookSeries? extracted, MetadataOverride value)
    {
        if (value.Series is null)
        {
            return extracted is null || value.SeriesPosition is null ? extracted : extracted with { Position = value.SeriesPosition };
        }

        return new BookSeries(value.Series, value.SeriesPosition ?? (extracted?.Name == value.Series ? extracted.Position : null));
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BookMetadata))]
[JsonSerializable(typeof(MetadataOverride))]
internal sealed partial class LibraryJsonContext : JsonSerializerContext
{
    public static BookMetadata ReadMetadata(string? json) =>
        string.IsNullOrEmpty(json) ? new BookMetadata() : JsonSerializer.Deserialize(json, Default.BookMetadata) ?? new BookMetadata();

    public static string Write(BookMetadata value) => JsonSerializer.Serialize(value, Default.BookMetadata);

    public static MetadataOverride? ReadOverride(string? json) =>
        string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize(json, Default.MetadataOverride);

    public static string Write(MetadataOverride value) => JsonSerializer.Serialize(value, Default.MetadataOverride);
}
