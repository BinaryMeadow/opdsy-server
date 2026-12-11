using System.Globalization;
using System.Text;
using System.Xml;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Models;

namespace Opdsy.Server.Opds.Atom;

internal sealed class AtomWriter(OpdsUrls urls, string serverTitle, IReadOnlyDictionary<int, PseStream> streams)
{
    private static readonly XmlWriterSettings Settings = new()
    {
        Encoding = new UTF8Encoding(false),
        Indent = true,
        OmitXmlDeclaration = false,
    };

    private static readonly (string Prefix, string Uri)[] Namespaces =
    [
        ("dc", AtomNames.DublinCore),
        ("opds", AtomNames.Opds),
        ("opensearch", AtomNames.OpenSearch),
        ("thr", AtomNames.Thread),
        ("pse", AtomNames.Pse),
    ];

    public byte[] Feed(OpdsFeed feed)
    {
        ArgumentNullException.ThrowIfNull(feed);
        return Write(xml =>
        {
            Root(xml, "feed");
            var updated = feed.Metadata.Modified ?? DateTimeOffset.UnixEpoch;
            var self = urls.Self();
            Text(xml, "id", self);
            Text(xml, "title", feed.Metadata.Title);
            Text(xml, "updated", Timestamp(updated));
            ServerAuthor(xml);
            Totals(xml, feed.Metadata);
            foreach (var link in feed.Links)
            {
                FeedLink(xml, link);
            }

            Link(xml, "alternate", urls.ToJson(self) ?? self, OpdsMediaTypes.Feed);
            Facets(xml, feed.Facets);
            Navigation(xml, feed.Navigation, updated);
            Groups(xml, feed.Groups, updated);
            foreach (var publication in feed.Publications ?? [])
            {
                PublicationEntry(xml, publication, standalone: false);
            }

            xml.WriteEndElement();
        });
    }

    public byte[] Entry(OpdsPublication publication)
    {
        ArgumentNullException.ThrowIfNull(publication);
        return Write(xml =>
        {
            Root(xml, "entry");
            PublicationBody(xml, publication, standalone: true);
            xml.WriteEndElement();
        });
    }

    public static byte[] OpenSearchDescription(OpdsUrls urls, string title)
    {
        ArgumentNullException.ThrowIfNull(urls);
        return Write(xml =>
        {
            xml.WriteStartElement("OpenSearchDescription", AtomNames.OpenSearch);
            Text(xml, "ShortName", Truncate(title, 16), AtomNames.OpenSearch);
            Text(xml, "Description", Truncate("Search " + title, 1024), AtomNames.OpenSearch);
            Text(xml, "InputEncoding", "UTF-8", AtomNames.OpenSearch);
            Text(xml, "OutputEncoding", "UTF-8", AtomNames.OpenSearch);
            Url(xml, OpdsMediaTypes.AtomAcquisition, urls.AtomSearchTemplate());
            Url(xml, "application/atom+xml", urls.AtomSearchTemplate());
            Url(xml, OpdsMediaTypes.Feed, urls.JsonSearchTemplate());
            xml.WriteEndElement();
        });
    }

    internal static string Clean(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                builder.Append(c).Append(value[++i]);
            }
            else if (XmlConvert.IsXmlChar(c))
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    internal static string Timestamp(DateTimeOffset value) =>
        HttpCaching.Truncate(value).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static byte[] Write(Action<XmlWriter> body)
    {
        using var stream = new MemoryStream();
        using (var xml = XmlWriter.Create(stream, Settings))
        {
            xml.WriteStartDocument();
            body(xml);
            xml.WriteEndDocument();
        }

        return stream.ToArray();
    }

    private static void Root(XmlWriter xml, string name)
    {
        xml.WriteStartElement(name, AtomNames.Atom);
        foreach (var (prefix, uri) in Namespaces)
        {
            xml.WriteAttributeString("xmlns", prefix, AtomNames.Xmlns, uri);
        }
    }

    private static void Text(XmlWriter xml, string name, string value, string ns = AtomNames.Atom) =>
        xml.WriteElementString(name, ns, Clean(value));

    private static void Url(XmlWriter xml, string type, string template)
    {
        xml.WriteStartElement("Url", AtomNames.OpenSearch);
        xml.WriteAttributeString("type", type);
        xml.WriteAttributeString("template", template);
        xml.WriteEndElement();
    }

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];

    private void ServerAuthor(XmlWriter xml)
    {
        xml.WriteStartElement("author", AtomNames.Atom);
        Text(xml, "name", serverTitle);
        Text(xml, "uri", urls.AtomStart());
        xml.WriteEndElement();
    }

    private static void Totals(XmlWriter xml, FeedMetadata metadata)
    {
        if (metadata.NumberOfItems is { } total)
        {
            Text(xml, "totalResults", Number(total), AtomNames.OpenSearch);
        }

        if (metadata.ItemsPerPage is { } size && metadata.CurrentPage is { } page)
        {
            Text(xml, "itemsPerPage", Number(size), AtomNames.OpenSearch);
            Text(xml, "startIndex", Number(((page - 1) * size) + 1), AtomNames.OpenSearch);
        }
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private void FeedLink(XmlWriter xml, OpdsLink link)
    {
        if (link.Rel == "search")
        {
            Link(xml, "search", urls.OpenSearchDescription(), OpdsMediaTypes.OpenSearchDescription, link.Title);
            Link(xml, "search", urls.AtomSearchTemplate(), OpdsMediaTypes.AtomAcquisition, link.Title);
            return;
        }

        var (href, type) = Translate(link);
        Link(xml, link.Rel ?? "related", href, type, link.Title);
    }

    private (string Href, string? Type) Translate(OpdsLink link)
    {
        if (link.Type == OpdsMediaTypes.Feed)
        {
            var href = urls.ToAtom(link.Href) ?? link.Href;
            return (href, urls.AtomFeedType(href));
        }

        return link.Type == OpdsMediaTypes.Publication
            ? (urls.ToAtom(link.Href) ?? link.Href, OpdsMediaTypes.AtomEntry)
            : (link.Href, link.Type);
    }

    private static void Link(XmlWriter xml, string rel, string href, string? type, string? title = null)
    {
        StartLink(xml, rel, href, type, title);
        xml.WriteEndElement();
    }

    private static void StartLink(XmlWriter xml, string rel, string href, string? type, string? title = null)
    {
        xml.WriteStartElement("link", AtomNames.Atom);
        xml.WriteAttributeString("rel", rel);
        xml.WriteAttributeString("href", Clean(href));
        if (type is not null)
        {
            xml.WriteAttributeString("type", type);
        }

        if (!string.IsNullOrEmpty(title))
        {
            xml.WriteAttributeString("title", Clean(title));
        }
    }

    private void Facets(XmlWriter xml, IReadOnlyList<OpdsFacet>? facets)
    {
        foreach (var facet in facets ?? [])
        {
            foreach (var link in facet.Links)
            {
                var (href, type) = Translate(link);
                StartLink(xml, AtomNames.FacetRel, href, type, link.Title);
                xml.WriteAttributeString("facetGroup", AtomNames.Opds, Clean(facet.Metadata.Title));
                if (link.Rel == "self")
                {
                    xml.WriteAttributeString("activeFacet", AtomNames.Opds, "true");
                }

                if (link.Properties?.NumberOfItems is { } count)
                {
                    xml.WriteAttributeString("count", AtomNames.Thread, Number(count));
                }

                xml.WriteEndElement();
            }
        }
    }

    private void Navigation(XmlWriter xml, IReadOnlyList<OpdsLink>? navigation, DateTimeOffset updated)
    {
        foreach (var link in navigation ?? [])
        {
            NavigationEntry(xml, link, link.Title ?? link.Href, link.Properties?.NumberOfItems, updated);
        }
    }

    private void Groups(XmlWriter xml, IReadOnlyList<OpdsGroup>? groups, DateTimeOffset updated)
    {
        var linked = (groups ?? [])
            .Select(group => (Group: group, Self: group.Links?.FirstOrDefault(l => l.Rel == "self")))
            .Where(g => g.Self is not null);
        foreach (var (group, self) in linked)
        {
            NavigationEntry(xml, self!, group.Metadata.Title, group.Metadata.NumberOfItems, updated);
        }
    }

    private void NavigationEntry(XmlWriter xml, OpdsLink link, string title, int? count, DateTimeOffset updated)
    {
        var (href, type) = Translate(link);
        xml.WriteStartElement("entry", AtomNames.Atom);
        Text(xml, "title", title);
        Text(xml, "id", href);
        Text(xml, "updated", Timestamp(updated));
        xml.WriteStartElement("content", AtomNames.Atom);
        xml.WriteAttributeString("type", "text");
        xml.WriteString(Clean(count is { } n ? Number(n) + (n == 1 ? " item" : " items") : title));
        xml.WriteEndElement();
        StartLink(xml, "subsection", href, type, title);
        if (count is { } items)
        {
            xml.WriteAttributeString("count", AtomNames.Thread, Number(items));
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private void PublicationEntry(XmlWriter xml, OpdsPublication publication, bool standalone)
    {
        xml.WriteStartElement("entry", AtomNames.Atom);
        PublicationBody(xml, publication, standalone);
        xml.WriteEndElement();
    }

    private void PublicationBody(XmlWriter xml, OpdsPublication publication, bool standalone)
    {
        var metadata = publication.Metadata;
        Text(xml, "title", metadata.Title);
        Text(xml, "id", metadata.Identifier);
        Text(xml, "updated", Timestamp(metadata.Modified));
        People(xml, metadata, standalone);
        DublinCore(xml, metadata);
        Categories(xml, metadata.Subject);
        if (!string.IsNullOrWhiteSpace(metadata.Description))
        {
            xml.WriteStartElement("content", AtomNames.Atom);
            xml.WriteAttributeString("type", "html");
            xml.WriteString(Clean(metadata.Description));
            xml.WriteEndElement();
        }

        Related(xml, metadata);
        foreach (var link in publication.Links)
        {
            PublicationLink(xml, link, standalone);
        }

        Images(xml, publication.Images);
        Stream(xml, publication.CatalogueId);
    }

    private void People(XmlWriter xml, PublicationMetadata metadata, bool standalone)
    {
        foreach (var author in metadata.Author ?? [])
        {
            Person(xml, "author", author);
        }

        if (standalone && metadata.Author is not { Count: > 0 })
        {
            ServerAuthor(xml);
        }

        IReadOnlyList<ContributorObject>?[] others =
        [
            metadata.Translator, metadata.Editor, metadata.Artist, metadata.Illustrator, metadata.Letterer,
            metadata.Penciler, metadata.Colorist, metadata.Inker, metadata.Narrator, metadata.Contributor,
        ];
        foreach (var contributor in others.SelectMany(list => list ?? []))
        {
            Person(xml, "contributor", contributor);
        }
    }

    private void Person(XmlWriter xml, string element, ContributorObject person)
    {
        xml.WriteStartElement(element, AtomNames.Atom);
        Text(xml, "name", person.Name);
        if (person.Links is [var link, ..])
        {
            Text(xml, "uri", Translate(link).Href);
        }

        xml.WriteEndElement();
    }

    private static void DublinCore(XmlWriter xml, PublicationMetadata metadata)
    {
        Text(xml, "identifier", metadata.Identifier, AtomNames.DublinCore);
        Optional(xml, "language", metadata.Language);
        Optional(xml, "publisher", metadata.Publisher);
        Optional(xml, "issued", metadata.Published?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    private static void Optional(XmlWriter xml, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            Text(xml, name, value, AtomNames.DublinCore);
        }
    }

    private static void Categories(XmlWriter xml, IReadOnlyList<SubjectObject>? subjects)
    {
        foreach (var subject in subjects ?? [])
        {
            xml.WriteStartElement("category", AtomNames.Atom);
            xml.WriteAttributeString("term", Clean(subject.Code ?? subject.Name));
            xml.WriteAttributeString("label", Clean(subject.Name));
            if (subject.Scheme is not null)
            {
                xml.WriteAttributeString("scheme", Clean(subject.Scheme));
            }

            xml.WriteEndElement();
        }
    }

    private void Related(XmlWriter xml, PublicationMetadata metadata)
    {
        foreach (var series in metadata.BelongsTo?.Series ?? [])
        {
            RelatedLink(xml, series.Links, series.Name);
        }

        foreach (var collection in metadata.BelongsTo?.Collection ?? [])
        {
            RelatedLink(xml, collection.Links, collection.Name);
        }

        foreach (var author in metadata.Author ?? [])
        {
            RelatedLink(xml, author.Links, author.Name);
        }
    }

    private void RelatedLink(XmlWriter xml, IReadOnlyList<OpdsLink>? links, string title)
    {
        if (links is [var link, ..])
        {
            var (href, type) = Translate(link);
            Link(xml, "related", href, type, title);
        }
    }

    private void PublicationLink(XmlWriter xml, OpdsLink link, bool standalone)
    {
        if (link.Rel == "self")
        {
            var (href, type) = Translate(link);
            Link(xml, standalone ? "self" : "alternate", href, type);
            if (standalone)
            {
                Link(xml, "alternate", link.Href, link.Type);
            }

            return;
        }

        if (link.Properties?.Availability is { State: "unavailable" })
        {
            return;
        }

        StartLink(xml, link.Rel ?? "related", link.Href, link.Type, link.Title);
        if (link.Size is { } size)
        {
            xml.WriteAttributeString("length", Number(size));
        }

        foreach (var indirect in link.Properties?.IndirectAcquisition ?? [])
        {
            Indirect(xml, indirect);
        }

        xml.WriteEndElement();
    }

    private static void Indirect(XmlWriter xml, IndirectAcquisition indirect)
    {
        xml.WriteStartElement("indirectAcquisition", AtomNames.Opds);
        xml.WriteAttributeString("type", indirect.Type);
        foreach (var child in indirect.Child ?? [])
        {
            Indirect(xml, child);
        }

        xml.WriteEndElement();
    }

    private static void Images(XmlWriter xml, IReadOnlyList<OpdsLink>? images)
    {
        if (images is not { Count: > 0 })
        {
            return;
        }

        var cover = images.FirstOrDefault(i => i.Href.Contains("/images/cover?", StringComparison.Ordinal) || i.Href.EndsWith("/images/cover", StringComparison.Ordinal));
        var thumbnail = images.FirstOrDefault(i => !ReferenceEquals(i, cover));
        if ((cover ?? thumbnail) is { } image)
        {
            Link(xml, AtomNames.ImageRel, image.Href, image.Type);
        }

        if ((thumbnail ?? cover) is { } small)
        {
            Link(xml, AtomNames.ThumbnailRel, small.Href, small.Type);
        }
    }

    private void Stream(XmlWriter xml, int publicationId)
    {
        if (!streams.TryGetValue(publicationId, out var stream))
        {
            return;
        }

        StartLink(xml, OpdsMediaTypes.PseStreamRel, urls.PseStream(publicationId), "image/jpeg");
        xml.WriteAttributeString("count", AtomNames.Pse, Number(stream.Count));
        if (stream.LastRead is { } page)
        {
            xml.WriteAttributeString("lastRead", AtomNames.Pse, Number(page));
        }

        if (stream.LastReadDate is { } date)
        {
            xml.WriteAttributeString("lastReadDate", AtomNames.Pse, Timestamp(date));
        }

        xml.WriteEndElement();
    }
}
