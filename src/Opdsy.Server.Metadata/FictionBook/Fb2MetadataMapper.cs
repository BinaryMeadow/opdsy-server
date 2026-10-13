using System.Globalization;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace Opdsy.Server.Metadata.FictionBook;

internal static class Fb2MetadataMapper
{
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    public static BookMetadata Map(XElement description)
    {
        var title = Child(description, "title-info");
        var publish = Child(description, "publish-info");
        var sequence = Children(title, "sequence").FirstOrDefault() ?? Children(publish, "sequence").FirstOrDefault();
        return new BookMetadata
        {
            Title = Text(title, "book-title") ?? Text(publish, "book-name"),
            Contributors =
            [
                .. Children(title, "author").Select(a => Person(a, ContributorRoles.Author)).OfType<BookContributor>(),
                .. Children(title, "translator").Select(a => Person(a, ContributorRoles.Translator)).OfType<BookContributor>(),
            ],
            Language = Text(title, "lang"),
            Publisher = Text(publish, "publisher"),
            Description = DescriptionSanitiser.Sanitise(Annotation(Child(title, "annotation"))),
            Published = Date(title, publish),
            Identifiers = Text(publish, "isbn") is { } isbn ? [new BookIdentifier(isbn, "isbn")] : [],
            Subjects =
            [
                .. Children(title, "genre").Select(g => BookFiles.Trim(g.Value)).OfType<string>().Select(g => new BookSubject(g, null, g)),
                .. BookFiles.SplitList(Text(title, "keywords"), ',', ';').Select(k => new BookSubject(k)),
            ],
            Series = SeriesFrom(sequence),
        };
    }

    public static string? CoverId(XElement description)
    {
        var image = Child(Child(description, "title-info"), "coverpage")?.Elements().FirstOrDefault(e => e.Name.LocalName == "image");
        var href = (string?)image?.Attribute(XLink + "href") ?? image?.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value;
        return href is { Length: > 1 } && href.StartsWith('#') ? href[1..] : null;
    }

    private static BookContributor? Person(XElement author, string role)
    {
        var first = Text(author, "first-name");
        var middle = Text(author, "middle-name");
        var last = Text(author, "last-name");
        var name = string.Join(' ', new[] { first, middle, last }.OfType<string>());
        if (name.Length == 0)
        {
            name = Text(author, "nickname") ?? "";
        }

        var sortAs = last is not null && first is not null ? $"{last}, {string.Join(' ', new[] { first, middle }.OfType<string>())}" : null;
        return name.Length == 0 ? null : new BookContributor(name, role, sortAs);
    }

    private static DateOnly? Date(XElement? title, XElement? publish)
    {
        var date = Child(title, "date");
        return Epub.EpubMetadataMapper.ParseDate((string?)date?.Attribute("value"))
            ?? Epub.EpubMetadataMapper.ParseDate(BookFiles.Trim(date?.Value))
            ?? Epub.EpubMetadataMapper.ParseDate(Text(publish, "year"));
    }

    private static BookSeries? SeriesFrom(XElement? sequence)
    {
        var name = BookFiles.Trim((string?)sequence?.Attribute("name"));
        if (name is null)
        {
            return null;
        }

        var number = decimal.TryParse((string?)sequence!.Attribute("number"), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n is >= -999_999 and <= 999_999
            ? decimal.Round(n, 3)
            : (decimal?)null;
        return new BookSeries(name, number);
    }

    private static string? Annotation(XElement? annotation)
    {
        if (annotation is null)
        {
            return null;
        }

        var builder = new StringBuilder();
        foreach (var node in annotation.Nodes())
        {
            AppendHtml(builder, node);
        }

        return builder.ToString();
    }

    private static void AppendHtml(StringBuilder builder, XNode node)
    {
        if (node is XText text)
        {
            builder.Append(WebUtility.HtmlEncode(text.Value));
            return;
        }

        if (node is not XElement element)
        {
            return;
        }

        var tag = element.Name.LocalName switch
        {
            "p" or "subtitle" => "p",
            "emphasis" => "em",
            "strong" => "strong",
            "empty-line" => "br",
            "cite" => "blockquote",
            _ => null,
        };
        if (tag == "br")
        {
            builder.Append("<br>");
            return;
        }

        builder.Append(tag is null ? "" : $"<{tag}>");
        foreach (var child in element.Nodes())
        {
            AppendHtml(builder, child);
        }

        builder.Append(tag is null ? " " : $"</{tag}>");
    }

    private static XElement? Child(XElement? parent, string name) => Children(parent, name).FirstOrDefault();

    private static IEnumerable<XElement> Children(XElement? parent, string name) =>
        parent?.Elements().Where(e => e.Name.LocalName == name) ?? [];

    private static string? Text(XElement? parent, string name) => BookFiles.Trim(Child(parent, name)?.Value);
}
