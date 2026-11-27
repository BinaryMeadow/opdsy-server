using System.Globalization;
using System.Text.RegularExpressions;

namespace Opdsy.Server.Metadata.Online;

public sealed record RetailTitleParts(string Title, string? Series, decimal? SeriesPosition, string? Subtitle = null);

public static partial class RetailTitle
{
    public static RetailTitleParts Parse(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        var (value, series, position) = Strip(title);
        return new RetailTitleParts(value.Length == 0 ? title.Trim() : value, series, position);
    }

    public static RetailTitleParts Parse(string title, string? subtitle)
    {
        var main = Parse(title);
        if (string.IsNullOrWhiteSpace(subtitle))
        {
            return main;
        }

        var (value, series, position) = Strip(subtitle);
        if (series is not null || value.Length < subtitle.Trim().Length)
        {
            value = FormatOnly().Replace(value, "").Trim();
        }

        var kept = value.Length > 0 && !main.Title.Contains(value, StringComparison.OrdinalIgnoreCase) ? value : null;
        return main.Series is null
            ? main with { Subtitle = kept, Series = series, SeriesPosition = position }
            : main with { Subtitle = kept };
    }

    private static (string Value, string? Series, decimal? Position) Strip(string text)
    {
        var value = Edition().Replace(text, "");
        string? series = null;
        decimal? position = null;
        var marker = SeriesMarker().Match(value);
        if (marker.Success)
        {
            series = marker.Groups["series"].Value.Trim();
            position = decimal.Parse(marker.Groups["position"].Value, CultureInfo.InvariantCulture);
            value = value.Remove(marker.Index, marker.Length);
        }

        var promoted = Promotion().Replace(value, "");
        if (marker.Success || promoted.Length < value.Length)
        {
            promoted = Format().Replace(promoted, "");
        }

        value = promoted;
        return (value.Trim().TrimEnd(':', '-', ',', ';').Trim(), series, position);
    }

    public static string Clean(string title) => Parse(title).Title;

    [GeneratedRegex(@"\s*[:\-]\s*(?:from|by)\s+(?:the\s+)?(?:(?:#\s*1|new\s+york\s+times|international|award[\s-]winning)\s+)*(?:bestselling\s+)?(?:creators?|authors?|illustrators?)\s+of\b.*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Promotion();

    [GeneratedRegex(@"\s*[\(\[]\s*(?:un)?abridged(?:\s+(?:edition|version|audiobook))?\s*[\)\]]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Edition();

    [GeneratedRegex(@"\s*[\(\[](?<series>[^\(\)\[\]#]+?)\s*(?:#|,?\s*(?:book|vol\.?|volume|no\.?|number)\s*)\s*(?<position>\d{1,4}(?:\.\d{1,2})?)\s*[\)\]]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SeriesMarker();

    [GeneratedRegex(@"\s*[:\-]\s*an?\s+(?:graphic\s+)?novel\b(?=\s*(?:[\(\[:]|$))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Format();

    [GeneratedRegex(@"^an?\s+(?:graphic\s+)?novel$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex FormatOnly();
}
