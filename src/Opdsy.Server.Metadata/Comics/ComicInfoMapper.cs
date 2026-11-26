using System.Globalization;
using System.Xml.Linq;

namespace Opdsy.Server.Metadata.Comics;

internal static class ComicInfoMapper
{
    private static readonly (string Element, string Role)[] Roles =
    [
        ("Writer", ContributorRoles.Author),
        ("Penciller", ContributorRoles.Penciler),
        ("Inker", ContributorRoles.Inker),
        ("Colorist", ContributorRoles.Colourist),
        ("Letterer", ContributorRoles.Letterer),
        ("CoverArtist", ContributorRoles.Artist),
        ("Editor", ContributorRoles.Editor),
        ("Translator", ContributorRoles.Translator),
    ];

    public static XElement? Load(Stream stream)
    {
        using (stream)
        {
            var root = SecureXml.Load(stream).Root;
            return root is not null && root.Name.LocalName == "ComicInfo" ? root : null;
        }
    }

    public static int? FrontCoverIndex(XElement? info)
    {
        var page = info?.Elements().FirstOrDefault(e => e.Name.LocalName == "Pages")?.Elements()
            .FirstOrDefault(p => string.Equals((string?)p.Attribute("Type"), "FrontCover", StringComparison.OrdinalIgnoreCase));
        return int.TryParse((string?)page?.Attribute("Image"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) ? index : null;
    }

    public static BookMetadata Map(XElement? info, int pageCount)
    {
        var baseline = new BookMetadata
        {
            NumberOfPages = pageCount > 0 ? pageCount : null,
            Accessibility = BookAccessibility.ForModes("visual"),
        };
        if (info is null)
        {
            return baseline;
        }

        var series = Value(info, "Series");
        var number = Value(info, "Number");
        return baseline with
        {
            Title = Value(info, "Title") ?? SeriesTitle(series, number),
            Contributors = [.. Contributors(info)],
            Language = Value(info, "LanguageISO"),
            Publisher = Value(info, "Publisher"),
            Description = DescriptionSanitiser.FromPlainText(Value(info, "Summary")),
            Published = Date(info),
            Identifiers = Value(info, "GTIN") is { } gtin ? [new BookIdentifier(gtin, "gtin")] : [],
            Subjects = [.. Subjects(info)],
            Series = series is null ? null : new BookSeries(series, Position(number)),
            Collections = [.. Collections(info)],
            ReadingProgression = IsRightToLeft(info) ? ReadingProgressions.RightToLeft : null,
            NumberOfPages = pageCount > 0 ? pageCount : PageCount(info),
            Rating = CommunityRating(Value(info, "CommunityRating")),
        };
    }

    private static BookRating? CommunityRating(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var rating) ? BookRating.Create(rating, source: "ComicInfo") : null;

    private static string? SeriesTitle(string? series, string? number) =>
        series is null ? null : number is null ? series : $"{series} #{number}";

    private static IEnumerable<BookContributor> Contributors(XElement info) =>
        Roles.SelectMany(r => BookFiles.SplitList(Value(info, r.Element), ',', ';').Select(n => new BookContributor(n, r.Role)));

    private static IEnumerable<BookSubject> Subjects(XElement info) =>
        BookFiles.SplitList(Value(info, "Genre"), ',', ';')
            .Concat(BookFiles.SplitList(Value(info, "Tags"), ',', ';'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(s => new BookSubject(s));

    private static IEnumerable<BookGroup> Collections(XElement info)
    {
        var arcs = BookFiles.SplitList(Value(info, "StoryArc"), ',').ToList();
        var arcNumbers = BookFiles.SplitList(Value(info, "StoryArcNumber"), ',').ToList();
        for (var i = 0; i < arcs.Count; i++)
        {
            yield return new BookGroup(arcs[i], CollectionKinds.StoryArc, i < arcNumbers.Count ? Position(arcNumbers[i]) : null);
        }

        foreach (var group in BookFiles.SplitList(Value(info, "SeriesGroup"), ','))
        {
            yield return new BookGroup(group);
        }
    }

    private static bool IsRightToLeft(XElement info) =>
        string.Equals(Value(info, "Manga"), "YesAndRightToLeft", StringComparison.OrdinalIgnoreCase);

    private static DateOnly? Date(XElement info)
    {
        if (!int.TryParse(Value(info, "Year"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var year) || year is < 1 or > 9999)
        {
            return null;
        }

        var month = Bounded(Value(info, "Month"), 1, 12);
        var day = Bounded(Value(info, "Day"), 1, DateTime.DaysInMonth(year, month));
        return new DateOnly(year, month, day);
    }

    private static int Bounded(string? value, int min, int max) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed >= min && parsed <= max ? parsed : min;

    private static int? PageCount(XElement info) =>
        int.TryParse(Value(info, "PageCount"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count > 0 ? count : null;

    private static decimal? Position(string? value) =>
        decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var position) && position is >= -999_999 and <= 999_999
            ? decimal.Round(position, 3)
            : null;

    private static string? Value(XElement info, string name) =>
        BookFiles.Trim(info.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value);
}
