using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Opdsy.Conformance.Checks;

internal static class Atom
{
    public const string MediaType = "application/atom+xml";
    public const string Accept = "application/atom+xml;profile=opds-catalog";
    public const string OpenSearchType = "application/opensearchdescription+xml";
    public const string PseStreamRel = "http://vaemendis.net/opds-pse/stream";
    public const string FacetRel = "http://opds-spec.org/facet";
    public const string ProgressionRel = "http://opds-spec.org/progression";
    public const string AuthDocumentRel = "http://opds-spec.org/auth/document";

    public static readonly XNamespace Ns = "http://www.w3.org/2005/Atom";
    public static readonly XNamespace OpdsNs = "http://opds-spec.org/2010/catalog";
    public static readonly XNamespace OpenSearchNs = "http://a9.com/-/spec/opensearch/1.1/";
    public static readonly XNamespace ThreadNs = "http://purl.org/syndication/thread/1.0";
    public static readonly XNamespace PseNs = "http://vaemendis.net/opds-pse/ns";

    private static int dumped;

    public static Uri Root(CheckContext context) => new(context.BaseUrl, "opds/v1.2");

    public static async Task<(Fetched Response, XElement? Document, string? Error)> FetchAsync(CheckContext context, Uri uri, CancellationToken cancellationToken)
    {
        var fetched = await Opds.FetchAsync(context, uri, cancellationToken, r => r.Headers.Accept.ParseAdd(Accept));
        if (fetched.Status != HttpStatusCode.OK)
        {
            return (fetched, null, $"{uri} returned {(int)fetched.Status}.");
        }

        XElement root;
        try
        {
            root = XDocument.Parse(fetched.Text).Root!;
        }
        catch (XmlException ex)
        {
            return (fetched, null, $"{uri} is not well-formed XML: {ex.Message}");
        }

        if ((TypeProblem(fetched, root) ?? StructureProblem(uri, root)) is { } problem)
        {
            return (fetched, null, problem);
        }

        await DumpAsync(context, fetched, cancellationToken);
        return (fetched, root, null);
    }

    public static string? Kind(Fetched fetched) => Parameter(fetched, "kind");

    public static IEnumerable<XElement> Links(XElement owner) => owner.Elements(Ns + "link");

    public static IEnumerable<XElement> Entries(XElement feed) => feed.Elements(Ns + "entry");

    public static XElement? Link(XElement owner, string rel, string? typePrefix = null) =>
        Links(owner).FirstOrDefault(l => Rel(l) == rel && (typePrefix is null || (Type(l)?.StartsWith(typePrefix, StringComparison.OrdinalIgnoreCase) ?? false)));

    public static string? Rel(XElement link) => (string?)link.Attribute("rel") ?? "alternate";

    public static string? Type(XElement link) => (string?)link.Attribute("type");

    public static Uri? Href(XElement? link, Uri baseUri) =>
        link?.Attribute("href")?.Value is { } href && Uri.TryCreate(baseUri, href, out var uri) ? uri : null;

    public static int? Number(XElement owner, XName name) =>
        int.TryParse((string?)owner.Element(name), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    public static int? Number(XAttribute? attribute) =>
        int.TryParse(attribute?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    public static bool IsAtomFeedType(string? type) =>
        type is not null && type.StartsWith(MediaType, StringComparison.OrdinalIgnoreCase) && !type.Contains("type=entry", StringComparison.OrdinalIgnoreCase);

    public static async Task<(JsonDocument? Document, string? Error)> AlternateJsonAsync(CheckContext context, Uri uri, XElement document, CancellationToken cancellationToken)
    {
        var alternate = Href(Links(document).FirstOrDefault(l => Rel(l) == "alternate" && Type(l) is Opds.FeedType or Opds.PublicationType), uri);
        if (alternate is null)
        {
            return (null, $"{uri} has no alternate link to its OPDS 2.0 equivalent.");
        }

        var type = Type(Links(document).First(l => Href(l, uri) == alternate))!;
        var (_, json, error) = await Opds.FetchJsonAsync(context, alternate, type, cancellationToken);
        if (json is null)
        {
            return (null, error);
        }

        var back = Opds.Links(json.RootElement).Where(l => Opds.HasRel(l, "alternate") && (Opds.Text(l, "type")?.StartsWith(MediaType, StringComparison.OrdinalIgnoreCase) ?? false));
        if (!back.Any(l => Opds.Resolve(alternate, l) == uri))
        {
            json.Dispose();
            return (null, $"{alternate} has no alternate link back to {uri}.");
        }

        return (json, null);
    }

    public static async Task<(XElement? Feed, Uri? Uri, string? Error)> FirstLibraryAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var librariesUri = new Uri(context.BaseUrl, "opds/v1.2/libraries");
        var (_, libraries, error) = await FetchAsync(context, librariesUri, cancellationToken);
        if (libraries is null)
        {
            return (null, null, error);
        }

        var start = Entries(libraries)
            .Select(e => Links(e).FirstOrDefault(l => Number(l.Attribute(ThreadNs + "count")) > 0))
            .Select(l => Href(l, librariesUri))
            .FirstOrDefault(u => u is not null);
        if (start is null)
        {
            return (null, null, null);
        }

        var (_, feed, feedError) = await FetchAsync(context, start, cancellationToken);
        return (feed, start, feedError);
    }

    private static string? TypeProblem(Fetched fetched, XElement root)
    {
        if (!string.Equals(fetched.MediaType, MediaType, StringComparison.OrdinalIgnoreCase) || Parameter(fetched, "profile") != "opds-catalog")
        {
            return $"{fetched.Uri} has Content-Type {fetched.ContentHeaders.ContentType}, expected {MediaType};profile=opds-catalog.";
        }

        if (root.Name == Ns + "feed")
        {
            return Kind(fetched) is "navigation" or "acquisition" ? null : $"{fetched.Uri} is a feed without kind=navigation or kind=acquisition.";
        }

        return root.Name == Ns + "entry" && Parameter(fetched, "type") == "entry" ? null : $"{fetched.Uri} is neither an Atom feed nor an entry typed type=entry.";
    }

    private static string? StructureProblem(Uri uri, XElement root)
    {
        foreach (var element in Entries(root).Prepend(root))
        {
            if (string.IsNullOrWhiteSpace((string?)element.Element(Ns + "id")) || string.IsNullOrWhiteSpace((string?)element.Element(Ns + "title"))
                || !DateTimeOffset.TryParse((string?)element.Element(Ns + "updated"), CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                return $"An element in {uri} lacks an atom:id, atom:title or a valid atom:updated.";
            }
        }

        return null;
    }

    private static string? Parameter(Fetched fetched, string name) =>
        fetched.ContentHeaders.ContentType?.Parameters.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.Value?.Trim('"');

    private static async Task DumpAsync(CheckContext context, Fetched fetched, CancellationToken cancellationToken)
    {
        if (context.AtomDump is null)
        {
            return;
        }

        Directory.CreateDirectory(context.AtomDump);
        var number = Interlocked.Increment(ref dumped);
        await File.WriteAllBytesAsync(Path.Combine(context.AtomDump, number.ToString("D5", CultureInfo.InvariantCulture) + ".xml"), fetched.Body, cancellationToken);
    }
}
