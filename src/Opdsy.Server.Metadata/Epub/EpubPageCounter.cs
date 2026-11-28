using System.Globalization;
using VersOne.Epub;
using VersOne.Epub.Schema;

namespace Opdsy.Server.Metadata.Epub;

internal static class EpubPageCounter
{
    private const int MaxPages = 100_000;

    public static int? PrintPages(EpubSchema schema)
    {
        var labels = NavPageLabels(schema);
        if (labels.Count == 0)
        {
            labels = schema.Epub2Ncx?.PageList?.Items
                .Select(t => t.NavigationLabels.FirstOrDefault()?.Text)
                .ToList() ?? [];
        }

        if (labels.Count == 0)
        {
            return null;
        }

        var highest = labels
            .Select(l => int.TryParse(l?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var page) ? page : 0)
            .DefaultIfEmpty(0)
            .Max();
        var pages = highest > 0 ? highest : labels.Count;
        return pages is > 0 and <= MaxPages ? pages : null;
    }

    public static async Task<int?> CountWordsAsync(EpubBookRef book)
    {
        var words = 0;
        foreach (var page in await book.GetReadingOrderAsync())
        {
            words += WordCounter.CountHtml(await page.ReadContentAsync());
        }

        return words > 0 ? words : null;
    }

    private static List<string?> NavPageLabels(EpubSchema schema) =>
        schema.Epub3NavDocument?.Navs
            .FirstOrDefault(n => n.Type == Epub3StructuralSemanticsProperty.PAGE_LIST)?.Ol?.Lis
            .Select(li => li.Anchor?.Text ?? li.Span?.Text)
            .ToList() ?? [];
}
