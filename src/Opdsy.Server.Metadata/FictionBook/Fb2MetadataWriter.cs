using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Opdsy.Server.Metadata.FictionBook;

public static class Fb2MetadataWriter
{
    private static readonly XmlSchemaOrder DescriptionOrder = new("title-info", "src-title-info", "document-info", "publish-info", "custom-info", "output");
    private static readonly XmlSchemaOrder TitleOrder = new(
        "genre", "author", "book-title", "annotation", "keywords", "date", "coverpage", "lang", "src-lang", "translator", "sequence");
    private static readonly XmlSchemaOrder PublishOrder = new("book-name", "publisher", "city", "year", "isbn", "sequence");

    public static bool Supports(string path) => string.Equals(Path.GetExtension(path), ".fb2", StringComparison.OrdinalIgnoreCase);

    public static Task<IReadOnlyList<string>> WriteAsync(string path, BookMetadataUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(update);
        return MetadataFileWriter.ReplaceAsync(path, temp => Task.Run(() => Rewrite(path, temp, update), cancellationToken), cancellationToken);
    }

    internal static IReadOnlyList<string> Apply(XDocument document, BookMetadataUpdate update)
    {
        var root = document.Root is { Name.LocalName: "FictionBook" } r ? r : throw new InvalidBookException("The FB2 document has no FictionBook root.");
        var ns = root.Name.Namespace;
        var description = root.Elements().FirstOrDefault(e => e.Name.LocalName == "description") ?? throw new InvalidBookException("The FB2 document has no description.");
        var title = Child(description, DescriptionOrder, "title-info");
        var written = new List<string>();

        if (update.Title is { } bookTitle)
        {
            TitleOrder.Set(title, "book-title", bookTitle);
            written.Add("title");
        }

        if (update.Authors is { Count: > 0 } authors)
        {
            XmlSchemaOrder.Remove(title, "author");
            foreach (var author in authors)
            {
                TitleOrder.Insert(title, Author(ns, author));
            }

            written.Add("authors");
        }

        if (MetadataFileWriter.Paragraphs(update.Description) is { Count: > 0 } paragraphs)
        {
            TitleOrder.Set(title, "annotation", paragraphs.Select(p => new XElement(ns + "p", p)));
            written.Add("description");
        }

        if (update.Language is { } language)
        {
            TitleOrder.Set(title, "lang", language);
            written.Add("language");
        }

        if (update.Tags is { Count: > 0 } tags)
        {
            TitleOrder.Set(title, "keywords", string.Join(", ", tags));
            written.Add("tags");
        }

        if (update.Series is { } series)
        {
            XmlSchemaOrder.Remove(title, "sequence");
            TitleOrder.Insert(title, Sequence(ns, series, update.SeriesPosition));
            written.Add("series");
        }

        written.AddRange(ApplyPublishing(description, title, update));
        return written;
    }

    private static IEnumerable<string> ApplyPublishing(XElement description, XElement title, BookMetadataUpdate update)
    {
        if (update.Published is { } published)
        {
            var year = published.Year.ToString(CultureInfo.InvariantCulture);
            TitleOrder.Set(title, "date", year).SetAttributeValue("value", published.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            PublishOrder.Set(Child(description, DescriptionOrder, "publish-info"), "year", year);
            yield return "published";
        }

        if (update.Publisher is { } publisher)
        {
            PublishOrder.Set(Child(description, DescriptionOrder, "publish-info"), "publisher", publisher);
            yield return "publisher";
        }
    }

    private static IReadOnlyList<string> Rewrite(string path, string temp, BookMetadataUpdate update)
    {
        XDocument document;
        using (var input = BookFiles.OpenSync(path))
        {
            document = SecureXml.Load(input, LoadOptions.PreserveWhitespace);
        }

        var written = Apply(document, update);
        document.Declaration = new XDeclaration("1.0", "utf-8", null);
        using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = XmlWriter.Create(output, new XmlWriterSettings { Indent = false, Encoding = new System.Text.UTF8Encoding(false) });
        document.Save(writer);
        return written;
    }

    private static XElement Child(XElement parent, XmlSchemaOrder order, string name)
    {
        if (parent.Elements().FirstOrDefault(e => e.Name.LocalName == name) is { } existing)
        {
            return existing;
        }

        var element = new XElement(parent.Name.Namespace + name);
        order.Insert(parent, element);
        return element;
    }

    private static XElement Author(XNamespace ns, string name)
    {
        var trimmed = name.Trim();
        var split = trimmed.LastIndexOf(' ');
        return split <= 0
            ? new XElement(ns + "author", new XElement(ns + "nickname", trimmed))
            : new XElement(ns + "author", new XElement(ns + "first-name", trimmed[..split].Trim()), new XElement(ns + "last-name", trimmed[(split + 1)..]));
    }

    private static XElement Sequence(XNamespace ns, string series, decimal? position)
    {
        var sequence = new XElement(ns + "sequence", new XAttribute("name", series));
        if (position is { } number)
        {
            sequence.SetAttributeValue("number", MetadataFileWriter.Number(number));
        }

        return sequence;
    }
}
