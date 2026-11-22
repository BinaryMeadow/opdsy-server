using System.Globalization;
using Opdsy.Server.Metadata;

namespace Opdsy.Server.Library.Organisation;

public sealed record OrganisationFields(string? Title, string? Author, string? Series, string? Language, int? Year, string? Format, IReadOnlyList<string> Tags)
{
    public const string UnknownAuthor = "Unknown author";

    public static readonly IReadOnlyList<string> FieldNames = ["author", "series", "title", "year", "language", "format", "tag"];

    public static OrganisationFields From(BookMetadata metadata, string relativePath)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(relativePath);
        return new OrganisationFields(
            metadata.Title,
            metadata.GetAuthors().Select(a => a.Name).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)),
            metadata.Series?.Name,
            metadata.Language,
            metadata.Published?.Year,
            FormatOf(relativePath),
            [.. metadata.Subjects.Select(s => s.Name).Where(n => !string.IsNullOrWhiteSpace(n))]);
    }

    public static string FormatOf(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        return Path.GetExtension(relativePath).TrimStart('.').ToLowerInvariant();
    }

    public string? Value(string field) => field switch
    {
        "title" => Blank(Title) ?? SafePathSegment.Fallback,
        "author" => Blank(Author) ?? UnknownAuthor,
        "series" => Blank(Series),
        "language" => Blank(Language),
        "year" => Year?.ToString(CultureInfo.InvariantCulture),
        "format" => Blank(Format),
        _ => null,
    };

    public bool HasValue(string field) => field switch
    {
        "title" => Blank(Title) is not null,
        "author" => Blank(Author) is not null,
        _ => Value(field) is not null,
    };

    public bool Matches(string field, string value)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(value);
        var expected = value.Trim();
        return field == "tag"
            ? Tags.Any(t => string.Equals(t.Trim(), expected, StringComparison.OrdinalIgnoreCase))
            : string.Equals(Value(field)?.Trim(), expected, StringComparison.OrdinalIgnoreCase);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
