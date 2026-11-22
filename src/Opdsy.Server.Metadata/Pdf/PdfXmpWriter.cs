using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Opdsy.Server.Metadata.Pdf;

internal static class PdfXmpWriter
{
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace X = "adobe:ns:meta/";

    public static byte[]? Rewrite(ReadOnlySpan<byte> xml, BookMetadataUpdate update, ICollection<string> written)
    {
        XDocument document;
        try
        {
            using var stream = new MemoryStream(xml.ToArray(), writable: false);
            document = SecureXml.Load(stream, LoadOptions.PreserveWhitespace);
        }
        catch (InvalidBookException)
        {
            return null;
        }

        var rdf = document.Descendants(Rdf + "RDF").FirstOrDefault();
        if (rdf is null)
        {
            return null;
        }

        var description = Description(rdf);
        Set(rdf, description, "title", "Alt", update.Title is { } title ? [title] : null, written, "title");
        Set(rdf, description, "creator", "Seq", update.Authors is { Count: > 0 } authors ? authors : null, written, "authors");
        Set(rdf, description, "description", "Alt", MetadataFileWriter.PlainText(update.Description) is { } text ? [text] : null, written, "description");
        Set(rdf, description, "subject", "Bag", update.Tags is { Count: > 0 } tags ? tags : null, written, "tags");
        Set(rdf, description, "language", "Bag", update.Language is { } language ? [language] : null, written, "language");
        Set(rdf, description, "publisher", "Bag", update.Publisher is { } publisher ? [publisher] : null, written, "publisher");
        Set(rdf, description, "date", "Seq", update.Published is { } date ? [date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)] : null, written, "published");
        return Serialise(document);
    }

    private static XElement Description(XElement rdf)
    {
        var existing = rdf.Elements(Rdf + "Description").FirstOrDefault(d => d.Elements().Any(e => e.Name.Namespace == Dc) || d.Attributes().Any(a => a.Name.Namespace == Dc))
            ?? rdf.Elements(Rdf + "Description").FirstOrDefault();
        if (existing is not null)
        {
            return existing;
        }

        var created = new XElement(Rdf + "Description", new XAttribute(Rdf + "about", string.Empty), new XAttribute(XNamespace.Xmlns + "dc", Dc.NamespaceName));
        rdf.Add(created);
        return created;
    }

    private static void Set(XElement rdf, XElement description, string name, string container, IReadOnlyList<string>? values, ICollection<string> written, string field)
    {
        if (values is null)
        {
            return;
        }

        foreach (var node in rdf.Elements(Rdf + "Description"))
        {
            node.Attribute(Dc + name)?.Remove();
            node.Elements(Dc + name).Remove();
        }

        var items = values.Select(v => container == "Alt"
            ? new XElement(Rdf + "li", new XAttribute(XNamespace.Xml + "lang", "x-default"), v)
            : new XElement(Rdf + "li", v));
        description.Add(new XElement(Dc + name, new XElement(Rdf + container, items)));
        if (!written.Contains(field))
        {
            written.Add(field);
        }
    }

    private static byte[] Serialise(XDocument document)
    {
        if (!document.Nodes().OfType<XProcessingInstruction>().Any(p => p.Target == "xpacket"))
        {
            document.AddFirst(new XProcessingInstruction("xpacket", "begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\""));
            document.Add(new XProcessingInstruction("xpacket", "end=\"w\""));
        }

        if (document.Root is { } root && root.Name != X + "xmpmeta" && root.Name.LocalName != "RDF")
        {
            throw new InvalidBookException("The PDF's XMP metadata has an unexpected structure.");
        }

        using var buffer = new MemoryStream();
        var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), OmitXmlDeclaration = true };
        using (var writer = XmlWriter.Create(buffer, settings))
        {
            document.Save(writer);
        }

        return buffer.ToArray();
    }
}
