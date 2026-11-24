using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Opdsy.Server.Metadata.Epub;

namespace Opdsy.Server.Metadata.Mobi;

public sealed partial class MobiContentReader(FormatLimits limits)
{
    public const string HtmlType = "text/html";
    private const string HtmlContentType = "text/html; charset=utf-8";
    private const string PartPrefix = "part";
    private const string PartSuffix = ".html";
    private const string ImagePrefix = "image";
    private const string AnchorPrefix = "filepos";
    private const int MaxBooks = 4;
    private const int MaxTocEntries = 5000;
    private const int MaxTagScan = 4096;
    private static readonly HtmlParser Parser = new();
    private static readonly string[] ImageIndexAttributes = ["recindex", "hirecindex", "lorecindex"];
    private static readonly string[] ImageSizeAttributes = ["width", "height"];

    private readonly Lock booksGate = new();
    private readonly Dictionary<BookKey, MobiBook> books = [];
    private readonly Queue<BookKey> bookOrder = new();

    public MobiContentReader()
        : this(FormatLimits.Default)
    {
    }

    public EpubStructure ReadStructure(string path)
    {
        var book = Book(path);
        return new EpubStructure(book.Title, null, [.. book.Parts.Select((_, i) => new EpubSpineItem(PartName(i), HtmlType, true, book.Sizes[i]))], book.Toc);
    }

    public EpubResource? ReadResource(string path, string entryPath)
    {
        ArgumentNullException.ThrowIfNull(entryPath);
        if (Index(entryPath, PartPrefix, PartSuffix) is { } part)
        {
            var book = Book(path);
            return part >= 1 && part <= book.Parts.Count ? new EpubResource(book.Parts[part - 1], HtmlContentType) : null;
        }

        return Index(entryPath, ImagePrefix, string.Empty) is { } image and > 0 ? Image(path, image) : null;
    }

    internal static string PartName(int index) => $"{PartPrefix}{(index + 1).ToString("D4", CultureInfo.InvariantCulture)}{PartSuffix}";

    internal static string ImageName(int index) => $"{ImagePrefix}{index.ToString("D5", CultureInfo.InvariantCulture)}";

    private static int? Index(string entryPath, string prefix, string suffix)
    {
        if (!entryPath.StartsWith(prefix, StringComparison.Ordinal) || !entryPath.EndsWith(suffix, StringComparison.Ordinal) || entryPath.Length <= prefix.Length + suffix.Length)
        {
            return null;
        }

        var digits = entryPath[prefix.Length..^suffix.Length];
        return digits.Length <= 6 && digits.All(char.IsAsciiDigit) ? int.Parse(digits, CultureInfo.InvariantCulture) : null;
    }

    private EpubResource? Image(string path, int index)
    {
        using var stream = BookFiles.OpenSync(path);
        var file = Open(stream);
        if (file.FirstImageIndex == MobiFile.NoImage)
        {
            return null;
        }

        var data = file.ReadRecord((long)file.FirstImageIndex + index - 1, limits.MaxPageBytes);
        return data is not null && ImageType(data) is { } type ? new EpubResource(data, type) : null;
    }

    private static string? ImageType(byte[] data) => data switch
    {
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
        [0x47, 0x49, 0x46, 0x38, ..] => "image/gif",
        [0x42, 0x4D, ..] => "image/bmp",
        _ => null,
    };

    private MobiFile Open(Stream stream)
    {
        try
        {
            return MobiFile.Open(stream, limits);
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException)
        {
            throw new InvalidBookException("The MOBI file could not be read.", ex);
        }
    }

    private MobiBook Book(string path)
    {
        var info = new FileInfo(path);
        var key = new BookKey(info.FullName, info.Length, info.LastWriteTimeUtc);
        lock (booksGate)
        {
            if (books.TryGetValue(key, out var cached))
            {
                return cached;
            }
        }

        var book = Convert(path);
        lock (booksGate)
        {
            if (books.TryAdd(key, book))
            {
                bookOrder.Enqueue(key);
                while (bookOrder.Count > MaxBooks)
                {
                    books.Remove(bookOrder.Dequeue());
                }
            }
        }

        return book;
    }

    private MobiBook Convert(string path)
    {
        using var stream = BookFiles.OpenSync(path);
        var file = Open(stream);
        string html;
        byte[] raw;
        try
        {
            raw = MobiText.Read(file, limits.MaxPageBytes);
            html = file.TextEncoding.GetString(InsertAnchors(raw));
        }
        catch (Exception ex) when (ex is ArgumentException or DecoderFallbackException)
        {
            throw new InvalidBookException("The MOBI text could not be decoded.", ex);
        }

        var tocAnchor = TocPattern().Match(html) is { Success: true } toc ? AnchorId(toc.Groups[1].Value) : null;
        var title = file.FullName ?? string.Empty;
        var chunks = PageBreakPattern().Split(html);
        var documents = chunks
            .Select(chunk => Parser.ParseDocument(SelfClosingPattern().Replace(chunk, "<$1$2></$1>")))
            .ToList();
        documents.ForEach(Clean);
        var kept = documents.Where(HasContent).ToList();
        if (kept.Count == 0)
        {
            throw new InvalidBookException("The MOBI book has no readable text.");
        }

        var sizes = PartSizes(documents, RawSectionSizes(raw, chunks.Length) ?? [.. chunks.Select(c => (long)file.TextEncoding.GetByteCount(c))]);

        var anchors = Anchors(documents, kept);
        foreach (var document in kept)
        {
            Link(document, anchors);
        }

        var tocEntries = tocAnchor is not null && anchors.TryGetValue(tocAnchor, out var tocPart) ? GuideToc(kept[tocPart], tocAnchor, anchors) : [];
        if (tocEntries.Count == 0)
        {
            tocEntries = HeadingToc(kept);
        }

        return new MobiBook(
            string.IsNullOrWhiteSpace(title) ? null : title,
            [.. kept.Select(d => Encoding.UTF8.GetBytes(Serialise(d, title)))],
            sizes,
            tocEntries);
    }

    private static List<long> PartSizes(List<IHtmlDocument> documents, List<long> lengths)
    {
        var sizes = new List<long>();
        long carried = 0;
        for (var i = 0; i < documents.Count; i++)
        {
            if (HasContent(documents[i]))
            {
                sizes.Add(carried + lengths[i]);
                carried = 0;
            }
            else if (sizes.Count > 0)
            {
                sizes[^1] += lengths[i];
            }
            else
            {
                carried += lengths[i];
            }
        }

        return sizes;
    }

    private static List<long>? RawSectionSizes(byte[] raw, int count)
    {
        var starts = RawPageBreakPattern().Matches(Encoding.Latin1.GetString(raw)).Select(m => (long)m.Index).Prepend(0).ToList();
        if (starts.Count != count)
        {
            return null;
        }

        return [.. starts.Select((start, i) => (i + 1 < starts.Count ? starts[i + 1] : raw.Length) - start)];
    }

    private static byte[] InsertAnchors(byte[] text)
    {
        var positions = FileposPattern().Matches(Encoding.Latin1.GetString(text))
            .Select(m => long.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : -1)
            .Where(p => p >= 0 && p <= text.Length)
            .Distinct()
            .Order()
            .ToList();
        if (positions.Count == 0)
        {
            return text;
        }

        using var output = new MemoryStream(text.Length + (positions.Count * 32));
        var copied = 0;
        foreach (var position in positions)
        {
            var target = Math.Max(copied, TagStart(text, (int)position));
            output.Write(text, copied, target - copied);
            output.Write(Encoding.ASCII.GetBytes($"<a id=\"{AnchorId(position.ToString(CultureInfo.InvariantCulture))}\"></a>"));
            copied = target;
        }

        output.Write(text, copied, text.Length - copied);
        return output.ToArray();
    }

    private static int TagStart(byte[] text, int position)
    {
        for (var i = position - 1; i >= 0 && i >= position - MaxTagScan; i--)
        {
            if (text[i] == '>')
            {
                return position;
            }

            if (text[i] == '<')
            {
                return i;
            }
        }

        return position;
    }

    private static void Clean(IHtmlDocument document)
    {
        foreach (var element in document.QuerySelectorAll("script, iframe, object, embed, form, guide, base, link, frame, frameset, applet, meta").ToList())
        {
            element.Remove();
        }

        foreach (var element in document.QuerySelectorAll("*").ToList())
        {
            foreach (var attribute in element.Attributes.Where(a => a.Name.StartsWith("on", StringComparison.OrdinalIgnoreCase) || a.Name.Contains(':', StringComparison.Ordinal)).ToList())
            {
                element.RemoveAttribute(attribute.Name);
            }

            if (element.LocalName.Contains(':', StringComparison.Ordinal))
            {
                Unwrap(element);
            }
            else if (element.LocalName == "img")
            {
                ImageSource(element);
            }
            else if (element.LocalName == "p")
            {
                Spacing(element);
            }
        }
    }

    private static void Unwrap(IElement element)
    {
        var parent = element.Parent;
        if (parent is null)
        {
            return;
        }

        while (element.FirstChild is { } child)
        {
            parent.InsertBefore(child, element);
        }

        element.Remove();
    }

    private static void ImageSource(IElement element)
    {
        var index = element.GetAttribute("recindex");
        foreach (var name in ImageIndexAttributes)
        {
            element.RemoveAttribute(name);
        }

        if (int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0)
        {
            element.SetAttribute("src", ImageName(value));
        }
        else if (!(element.GetAttribute("src")?.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ?? false))
        {
            element.RemoveAttribute("src");
        }

        foreach (var name in ImageSizeAttributes)
        {
            if (element.GetAttribute(name)?.TrimEnd().EndsWith('%') == true)
            {
                element.RemoveAttribute(name);
            }
        }
    }

    private static void Spacing(IElement element)
    {
        var styles = new List<string>();
        if (Length(element.GetAttribute("width")) is { } indent)
        {
            styles.Add($"text-indent: {indent}");
        }

        if (Length(element.GetAttribute("height")) is { } margin)
        {
            styles.Add($"margin-top: {margin}");
        }

        element.RemoveAttribute("width");
        element.RemoveAttribute("height");
        if (styles.Count > 0)
        {
            var existing = element.GetAttribute("style");
            if (!string.IsNullOrWhiteSpace(existing))
            {
                styles.Insert(0, existing.TrimEnd(';', ' '));
            }

            element.SetAttribute("style", string.Join("; ", styles));
        }
    }

    private static string? Length(string? value) =>
        value is not null && LengthPattern().IsMatch(value) ? (value.All(c => char.IsAsciiDigit(c) || c is '.' or '-') ? value + "px" : value) : null;

    private static bool HasContent(IHtmlDocument document) =>
        document.Body is { } body && (!string.IsNullOrWhiteSpace(body.TextContent) || body.QuerySelector("img, svg") is not null);

    private static Dictionary<string, int> Anchors(List<IHtmlDocument> documents, List<IHtmlDocument> kept)
    {
        var anchors = new Dictionary<string, int>(StringComparer.Ordinal);
        var next = 0;
        foreach (var document in documents)
        {
            var target = Math.Min(next, kept.Count - 1);
            if (next < kept.Count && ReferenceEquals(kept[next], document))
            {
                target = next++;
            }

            foreach (var element in document.QuerySelectorAll("[id]"))
            {
                anchors.TryAdd(element.Id!, target);
            }
        }

        return anchors;
    }

    private static void Link(IHtmlDocument document, Dictionary<string, int> anchors)
    {
        foreach (var link in document.QuerySelectorAll("a[filepos]").ToList())
        {
            var id = AnchorId(link.GetAttribute("filepos")!);
            link.RemoveAttribute("filepos");
            if (anchors.TryGetValue(id, out var part))
            {
                link.SetAttribute("href", $"{PartName(part)}#{id}");
            }
        }

        foreach (var link in document.QuerySelectorAll("[href]").ToList())
        {
            var href = link.GetAttribute("href")!.Trim();
            if (href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) || href.StartsWith("kindle:", StringComparison.OrdinalIgnoreCase))
            {
                link.RemoveAttribute("href");
            }
        }
    }

    private static string AnchorId(string position)
    {
        var digits = position.Trim().Trim('"', '\'').TrimStart('0');
        return AnchorPrefix + (digits.Length == 0 ? "0" : digits);
    }

    private static List<EpubTocEntry> GuideToc(IHtmlDocument document, string anchorId, Dictionary<string, int> anchors)
    {
        var anchor = document.GetElementById(anchorId);
        var entries = new List<EpubTocEntry>();
        foreach (var link in document.QuerySelectorAll("a[href]"))
        {
            if (entries.Count >= MaxTocEntries)
            {
                break;
            }

            var href = link.GetAttribute("href")!;
            var hash = href.IndexOf('#', StringComparison.Ordinal);
            var label = Normalise(link.TextContent);
            var after = anchor is null || (anchor.CompareDocumentPosition(link) & DocumentPositions.Following) != 0;
            if (after && hash > 0 && label.Length > 0 && anchors.ContainsKey(href[(hash + 1)..]) && href[..hash] != PartName(anchors[anchorId]))
            {
                entries.Add(new EpubTocEntry(label, href, 0));
            }
        }

        return entries;
    }

    private static List<EpubTocEntry> HeadingToc(List<IHtmlDocument> documents)
    {
        var headings = documents
            .SelectMany((d, i) => d.QuerySelectorAll("h1, h2, h3").Select(h => (Part: i, Heading: h, Level: h.LocalName[1] - '0', Label: Normalise(h.TextContent))))
            .Where(h => h.Label.Length > 0)
            .Take(MaxTocEntries)
            .ToList();
        if (headings.Count == 0)
        {
            return [];
        }

        var top = headings.Min(h => h.Level);
        var entries = new List<EpubTocEntry>(headings.Count);
        var counter = 0;
        foreach (var (part, heading, level, label) in headings)
        {
            if (string.IsNullOrEmpty(heading.Id))
            {
                heading.Id = $"heading{(++counter).ToString(CultureInfo.InvariantCulture)}";
            }

            entries.Add(new EpubTocEntry(label, $"{PartName(part)}#{heading.Id}", level - top));
        }

        return entries;
    }

    private static string Serialise(IHtmlDocument document, string title) =>
        $"<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>{WebUtility.HtmlEncode(title)}</title></head><body>{document.Body?.InnerHtml}</body></html>";

    private static string Normalise(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [GeneratedRegex(@"filepos\s*=\s*[""']?0*(\d{1,10})", RegexOptions.IgnoreCase)]
    private static partial Regex FileposPattern();

    [GeneratedRegex(@"<reference\b[^>]*\btype\s*=\s*[""']?toc\b[^>]*\bfilepos\s*=\s*[""']?(\d{1,10})", RegexOptions.IgnoreCase)]
    private static partial Regex TocPattern();

    [GeneratedRegex(@"<mbp:pagebreak\b[^>]*>(?:\s*</mbp:pagebreak>)?", RegexOptions.IgnoreCase)]
    private static partial Regex PageBreakPattern();

    [GeneratedRegex(@"<\s*(?:mbp:)?pagebreak[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex RawPageBreakPattern();

    [GeneratedRegex(@"<(?!(?:img|br|hr|meta|link|input|col|area|base|wbr|param|source|track|embed)\b)([a-zA-Z][\w:]*)(\s[^<>]*?)?\s*/>")]
    private static partial Regex SelfClosingPattern();

    [GeneratedRegex(@"^-?\d+(\.\d+)?(em|pt|px|%)?$")]
    private static partial Regex LengthPattern();

    private sealed record MobiBook(string? Title, IReadOnlyList<byte[]> Parts, IReadOnlyList<long> Sizes, List<EpubTocEntry> Toc);

    private readonly record struct BookKey(string Path, long Length, DateTime LastWrite);
}
