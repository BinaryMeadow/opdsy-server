using System.Xml.Linq;

namespace Opdsy.Server.Metadata.Pdf;

internal static class PdfXmpMapper
{
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace Xmp = "http://ns.adobe.com/xap/1.0/";

    public static BookMetadata Read(ReadOnlySpan<byte> xml, long limit)
    {
        if (xml.Length == 0 || xml.Length > limit)
        {
            return new BookMetadata();
        }

        using var stream = new MemoryStream(xml.ToArray(), writable: false);
        XDocument document;
        try
        {
            document = SecureXml.Load(stream);
        }
        catch (InvalidBookException)
        {
            return new BookMetadata();
        }

        return new BookMetadata
        {
            Title = First(document, Dc + "title"),
            Contributors = [.. Items(document, Dc + "creator").Select(c => new BookContributor(c, ContributorRoles.Author))],
            Description = DescriptionSanitiser.FromPlainText(First(document, Dc + "description")),
            Subjects = [.. Items(document, Dc + "subject").Select(s => new BookSubject(s))],
            Language = First(document, Dc + "language"),
            Publisher = First(document, Dc + "publisher"),
            Published = Epub.EpubMetadataMapper.ParseDate(First(document, Dc + "date") ?? First(document, Xmp + "CreateDate")),
        };
    }

    private static string? First(XDocument document, XName name) => Items(document, name).FirstOrDefault()
        ?? BookFiles.Trim(document.Descendants().Select(d => d.Attribute(name)?.Value).FirstOrDefault(v => v is not null));

    private static IEnumerable<string> Items(XDocument document, XName name) =>
        document.Descendants(name)
            .SelectMany(e => e.Descendants(Rdf + "li").Any() ? e.Descendants(Rdf + "li").Select(l => l.Value) : [e.Value])
            .Select(BookFiles.Trim)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal);
}
