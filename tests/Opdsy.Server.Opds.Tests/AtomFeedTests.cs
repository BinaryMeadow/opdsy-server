using System.Globalization;
using System.Net;
using System.Xml.Linq;
using static Opdsy.Server.Opds.Tests.PaginationTests;

namespace Opdsy.Server.Opds.Tests;

public sealed class AtomFeedTests : IAsyncLifetime
{
    internal static readonly XNamespace AtomNs = "http://www.w3.org/2005/Atom";
    internal static readonly XNamespace Opds = "http://opds-spec.org/2010/catalog";
    internal static readonly XNamespace OpenSearch = "http://a9.com/-/spec/opensearch/1.1/";
    internal static readonly XNamespace Thread = "http://purl.org/syndication/thread/1.0";
    internal static readonly XNamespace Dc = "http://purl.org/dc/terms/";
    internal static readonly XNamespace Pse = "http://vaemendis.net/opds-pse/ns";

    private const string Navigation = "application/atom+xml;profile=opds-catalog;kind=navigation";
    private const string Acquisition = "application/atom+xml;profile=opds-catalog;kind=acquisition";
    private const string Entry = "application/atom+xml;type=entry;profile=opds-catalog";
    private const string AppAccept = "application/opds+json, application/atom+xml;q=0.9, application/xml;q=0.8, */*;q=0.7";

    private OpdsTestHost host = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        host = await OpdsTestHost.StartAsync();
        await StandardCatalogue.SeedAsync(host);
        host.Access.UserId = 1;
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    [Theory]
    [InlineData("root", "/opds/v1.2")]
    [InlineData("libraries", "/opds/v1.2/libraries")]
    [InlineData("library", "/opds/v1.2/libraries/1")]
    [InlineData("publication", "/opds/v1.2/publications/1")]
    [InlineData("authors", "/opds/v1.2/authors")]
    [InlineData("series", "/opds/v1.2/series/1")]
    [InlineData("collection", "/opds/v1.2/collections/1")]
    public async Task Atom_documents_match_snapshot(string name, string path)
    {
        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await Snapshot.MatchXmlAsync(await response.Content.ReadAsStringAsync(Token), name);
    }

    [Theory]
    [InlineData("/opds/v1.2", Navigation)]
    [InlineData("/opds/v1.2/", Navigation)]
    [InlineData("/opds/v1.2/libraries", Navigation)]
    [InlineData("/opds/v1.2/tags", Navigation)]
    [InlineData("/opds/v1.2/languages", Navigation)]
    [InlineData("/opds/v1.2/series", Navigation)]
    [InlineData("/opds/v1.2/collections", Navigation)]
    [InlineData("/opds/v1.2/collections/1", Acquisition)]
    [InlineData("/opds/v1.2/libraries/1", Acquisition)]
    [InlineData("/opds/v1.2/tags/1", Acquisition)]
    [InlineData("/opds/v1.2/series/1", Acquisition)]
    [InlineData("/opds/v1.2/contributors/1", Acquisition)]
    [InlineData("/opds/v1.2/recent", Acquisition)]
    [InlineData("/opds/v1.2/search?query=lantern", Acquisition)]
    [InlineData("/opds/v1.2/publications/1", Entry)]
    public async Task Atom_documents_declare_their_kind_and_accept_the_app_header(string path, string type)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.TryAddWithoutValidation("Accept", AppAccept);
        using var response = await host.Client.SendAsync(request, Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(type, response.Content.Headers.ContentType!.ToString().Replace(" ", string.Empty, StringComparison.Ordinal));
        Assert.True(response.Headers.CacheControl is { Private: true, NoCache: true });
        Assert.NotNull(response.Headers.ETag);
        var document = XDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.Equal(AtomNs, document.Root!.Name.Namespace);
    }

    [Fact]
    public async Task Json_only_clients_get_406_from_atom_and_atom_clients_get_406_from_json()
    {
        using var json = new HttpRequestMessage(HttpMethod.Get, new Uri("/opds/v1.2", UriKind.Relative));
        json.Headers.Accept.ParseAdd("application/opds+json");
        using var atom = new HttpRequestMessage(HttpMethod.Get, new Uri("/opds/v2", UriKind.Relative));
        atom.Headers.Accept.ParseAdd("application/atom+xml");
        using var xml = new HttpRequestMessage(HttpMethod.Get, new Uri("/opds/v1.2/recent", UriKind.Relative));
        xml.Headers.Accept.ParseAdd("application/xml");

        using var first = await host.Client.SendAsync(json, Token);
        using var second = await host.Client.SendAsync(atom, Token);
        using var third = await host.Client.SendAsync(xml, Token);

        Assert.Equal(HttpStatusCode.NotAcceptable, first.StatusCode);
        Assert.Equal(HttpStatusCode.NotAcceptable, second.StatusCode);
        Assert.Equal(HttpStatusCode.OK, third.StatusCode);
    }

    [Theory]
    [InlineData("/opds/v2", "/opds/v1.2")]
    [InlineData("/opds/v2/libraries", "/opds/v1.2/libraries")]
    [InlineData("/opds/v2/libraries/1?sort=added", "/opds/v1.2/libraries/1?sort=added")]
    [InlineData("/opds/v2/search?query=lantern", "/opds/v1.2/search?query=lantern")]
    public async Task Alternate_links_point_both_ways(string json, string atom)
    {
        using var feed = await GetAsync(host, json);
        var alternate = feed.RootElement.GetProperty("links").EnumerateArray().Single(l => l.GetProperty("rel").GetString() == "alternate");
        var document = await GetXmlAsync(host, atom);
        var back = AtomLinks(document.Root!).Single(l => (string?)l.Attribute("rel") == "alternate");

        Assert.Equal("http://localhost" + atom, alternate.GetProperty("href").GetString());
        Assert.StartsWith("application/atom+xml;profile=opds-catalog;kind=", alternate.GetProperty("type").GetString(), StringComparison.Ordinal);
        Assert.Equal("http://localhost" + json, (string?)back.Attribute("href"));
        Assert.Equal("application/opds+json", (string?)back.Attribute("type"));
        Assert.Equal("http://localhost" + atom, document.Root!.Element(AtomNs + "id")!.Value);
    }

    [Fact]
    public async Task Publication_documents_link_to_each_other()
    {
        using var json = await GetAsync(host, "/opds/v2/publications/1");
        var entry = await GetXmlAsync(host, "/opds/v1.2/publications/1");
        var links = AtomLinks(entry.Root!).ToList();

        Assert.Contains(json.RootElement.GetProperty("links").EnumerateArray(), l =>
            l.GetProperty("rel").GetString() == "alternate" && l.GetProperty("href").GetString() == "http://localhost/opds/v1.2/publications/1"
            && l.GetProperty("type").GetString() == Entry);
        Assert.Contains(links, l => (string?)l.Attribute("rel") == "self" && (string?)l.Attribute("href") == "http://localhost/opds/v1.2/publications/1");
        Assert.Contains(links, l => (string?)l.Attribute("rel") == "alternate" && (string?)l.Attribute("href") == "http://localhost/opds/v2/publications/1");
        Assert.Equal("entry", entry.Root!.Name.LocalName);
    }

    [Fact]
    public async Task Entries_carry_dublin_core_people_categories_and_resource_links()
    {
        var feed = await GetXmlAsync(host, "/opds/v1.2/libraries/1");
        var entry = feed.Root!.Elements(AtomNs + "entry").Single(e => e.Element(AtomNs + "title")!.Value == "The Lantern Keeper");
        var links = AtomLinks(entry).ToList();

        Assert.Equal("urn:uuid:00000000-0000-0000-0000-000000000001", entry.Element(AtomNs + "id")!.Value);
        Assert.Equal("urn:uuid:00000000-0000-0000-0000-000000000001", entry.Element(Dc + "identifier")!.Value);
        Assert.Equal("en-GB", entry.Element(Dc + "language")!.Value);
        Assert.Equal("Sample Press", entry.Element(Dc + "publisher")!.Value);
        Assert.Equal("2001-02-03", entry.Element(Dc + "issued")!.Value);
        Assert.Equal("2025-03-04T05:07:07Z", entry.Element(AtomNs + "updated")!.Value);
        Assert.Equal("Ada Quill", entry.Element(AtomNs + "author")!.Element(AtomNs + "name")!.Value);
        Assert.StartsWith("http://localhost/opds/v1.2/contributors/", entry.Element(AtomNs + "author")!.Element(AtomNs + "uri")!.Value, StringComparison.Ordinal);
        Assert.Equal(["Bram Fennick", "Cora Voice"], entry.Elements(AtomNs + "contributor").Select(c => c.Element(AtomNs + "name")!.Value).Order(StringComparer.Ordinal));
        Assert.Contains(entry.Elements(AtomNs + "category"), c => (string?)c.Attribute("label") == "Fiction / General" && (string?)c.Attribute("scheme") == "https://www.bisg.org/bisac");
        Assert.Equal("html", (string?)entry.Element(AtomNs + "content")!.Attribute("type"));
        Assert.Equal("A keeper tends a lantern.", entry.Element(AtomNs + "content")!.Value);
        Assert.Contains(links, l => (string?)l.Attribute("rel") == "related" && (string?)l.Attribute("title") == "The Lantern Cycle"
            && ((string?)l.Attribute("href"))!.StartsWith("http://localhost/opds/v1.2/series/", StringComparison.Ordinal)
            && (string?)l.Attribute("type") == Acquisition);
        Assert.Contains(links, l => (string?)l.Attribute("rel") == "http://opds-spec.org/acquisition/open-access"
            && (string?)l.Attribute("type") == "application/epub+zip" && (string?)l.Attribute("length") == "1001");
        Assert.Contains(links, l => (string?)l.Attribute("rel") == "http://opds-spec.org/image" && ((string?)l.Attribute("href"))!.Contains("/images/cover?v=", StringComparison.Ordinal));
        Assert.Contains(links, l => (string?)l.Attribute("rel") == "http://opds-spec.org/image/thumbnail" && ((string?)l.Attribute("href"))!.Contains("/images/thumbnail-512?v=", StringComparison.Ordinal));
        Assert.Contains(links, l => (string?)l.Attribute("rel") == "http://opds-spec.org/progression"
            && (string?)l.Attribute("href") == "http://localhost/opds/v2/publications/1/progression"
            && (string?)l.Attribute("type") == "application/opds-progression+json");
        Assert.Contains(links, l => (string?)l.Attribute("rel") == "alternate" && (string?)l.Attribute("href") == "http://localhost/opds/v1.2/publications/1" && (string?)l.Attribute("type") == Entry);
        Assert.DoesNotContain(links, l => l.Attribute(Pse + "count") is not null);
    }

    [Fact]
    public async Task Unavailable_files_are_not_offered_for_acquisition()
    {
        var entry = await GetXmlAsync(host, "/opds/v1.2/publications/2");

        Assert.DoesNotContain(AtomLinks(entry.Root!), l => ((string?)l.Attribute("rel"))!.StartsWith("http://opds-spec.org/acquisition", StringComparison.Ordinal));
        Assert.Contains("Ada Quill", entry.Root!.Elements(AtomNs + "author").Select(a => a.Element(AtomNs + "name")!.Value));
    }

    [Fact]
    public async Task Navigation_feeds_list_subsection_entries_with_counts()
    {
        var root = await GetXmlAsync(host, "/opds/v1.2");
        var entries = root.Root!.Elements(AtomNs + "entry").ToList();
        var libraries = entries.Single(e => e.Element(AtomNs + "title")!.Value == "Libraries");
        var first = AtomLinks(libraries).First();

        Assert.Equal("subsection", (string?)first.Attribute("rel"));
        Assert.Equal("http://localhost/opds/v1.2/libraries", (string?)first.Attribute("href"));
        Assert.Equal(Navigation, (string?)first.Attribute("type"));
        Assert.Equal("2", (string?)first.Attribute(Thread + "count"));
        Assert.Equal("2 items", libraries.Element(AtomNs + "content")!.Value);
        Assert.Contains(entries, e => e.Element(AtomNs + "title")!.Value == "Recently added"
            && (string?)AtomLinks(e).First().Attribute("href") == "http://localhost/opds/v1.2/recent"
            && (string?)AtomLinks(e).First().Attribute("type") == Acquisition);
        Assert.Contains(AtomLinks(root.Root!), l => (string?)l.Attribute("rel") == "http://opds-spec.org/auth/document");
        Assert.Contains(AtomLinks(root.Root!), l => (string?)l.Attribute("rel") == "start" && (string?)l.Attribute("href") == "http://localhost/opds/v1.2");
        Assert.Equal("OPDSy Server", root.Root!.Element(AtomNs + "author")!.Element(AtomNs + "name")!.Value);
    }

    [Fact]
    public async Task Search_links_offer_an_opensearch_description_and_a_direct_template()
    {
        var feed = await GetXmlAsync(host, "/opds/v1.2/libraries/1");
        var search = AtomLinks(feed.Root!).Where(l => (string?)l.Attribute("rel") == "search").ToList();

        Assert.Contains(search, l => (string?)l.Attribute("type") == "application/opensearchdescription+xml" && (string?)l.Attribute("href") == "http://localhost/opds/v1.2/opensearch.xml");
        Assert.Contains(search, l => (string?)l.Attribute("type") == Acquisition && (string?)l.Attribute("href") == "http://localhost/opds/v1.2/search?query={searchTerms}");

        using var response = await host.Client.GetAsync(new Uri("/opds/v1.2/opensearch.xml", UriKind.Relative), Token);
        using var headRequest = new HttpRequestMessage(HttpMethod.Head, new Uri("/opds/v1.2/opensearch.xml", UriKind.Relative));
        using var head = await host.Client.SendAsync(headRequest, Token);
        var description = XDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        var urls = description.Root!.Elements(OpenSearch + "Url").ToList();

        Assert.Equal("application/opensearchdescription+xml", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("application/opensearchdescription+xml", head.Content.Headers.ContentType!.MediaType);
        Assert.Equal("OpenSearchDescription", description.Root!.Name.LocalName);
        Assert.Equal(OpenSearch, description.Root!.Name.Namespace);
        Assert.Contains(urls, u => (string?)u.Attribute("type") == Acquisition && (string?)u.Attribute("template") == "http://localhost/opds/v1.2/search?query={searchTerms}");
        Assert.Contains(urls, u => (string?)u.Attribute("type") == "application/opds+json" && (string?)u.Attribute("template") == "http://localhost/opds/v2/search?query={searchTerms}");
        Assert.True(description.Root!.Element(OpenSearch + "ShortName")!.Value.Length <= 16);
    }

    [Fact]
    public async Task Search_results_are_served_as_atom()
    {
        var feed = await GetXmlAsync(host, "/opds/v1.2/search?query=lantern");

        Assert.Contains(feed.Root!.Elements(AtomNs + "entry"), e => e.Element(AtomNs + "title")!.Value == "The Lantern Keeper");
    }

    [Fact]
    public async Task Facet_counts_match_the_json_feed_exactly()
    {
        foreach (var path in new[] { "/libraries/1", "/libraries/1?language=fr", "/search?query=lantern", "/recent" })
        {
            using var json = await GetAsync(host, "/opds/v2" + path);
            var atom = await GetXmlAsync(host, "/opds/v1.2" + path);
            var expected = json.RootElement.GetProperty("facets").EnumerateArray()
                .SelectMany(f => f.GetProperty("links").EnumerateArray().Select(l => Facet(
                    f.GetProperty("metadata").GetProperty("title").GetString()!,
                    l.GetProperty("title").GetString()!,
                    l.TryGetProperty("properties", out var p) && p.TryGetProperty("numberOfItems", out var n) ? n.GetInt32().ToString(CultureInfo.InvariantCulture) : null,
                    l.TryGetProperty("rel", out var rel) && rel.GetString() == "self",
                    l.GetProperty("href").GetString()!.Replace("/opds/v2", "/opds/v1.2", StringComparison.Ordinal))))
                .ToList();
            var actual = AtomLinks(atom.Root!)
                .Where(l => (string?)l.Attribute("rel") == "http://opds-spec.org/facet")
                .Select(l => Facet(
                    (string)l.Attribute(Opds + "facetGroup")!,
                    (string)l.Attribute("title")!,
                    (string?)l.Attribute(Thread + "count"),
                    (string?)l.Attribute(Opds + "activeFacet") == "true",
                    (string)l.Attribute("href")!))
                .ToList();

            Assert.NotEmpty(expected);
            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public async Task Paged_feeds_carry_opensearch_totals_and_navigation_links()
    {
        await using var paged = await OpdsTestHost.StartAsync(pageSize: 2);
        await SeedBooksAsync(paged, 5);

        var first = await GetXmlAsync(paged, "/opds/v1.2/libraries/1");
        var next = Href(first, "next")!;
        var second = await GetXmlAsync(paged, next);
        var last = await GetXmlAsync(paged, Href(first, "last")!);

        Assert.Equal("5", first.Root!.Element(OpenSearch + "totalResults")!.Value);
        Assert.Equal("2", first.Root!.Element(OpenSearch + "itemsPerPage")!.Value);
        Assert.Equal("1", first.Root!.Element(OpenSearch + "startIndex")!.Value);
        Assert.Null(Href(first, "previous"));
        Assert.StartsWith("http://localhost/opds/v1.2/libraries/1?page=2", next, StringComparison.Ordinal);
        Assert.Equal("3", second.Root!.Element(OpenSearch + "startIndex")!.Value);
        Assert.Equal("http://localhost/opds/v1.2/libraries/1", Href(second, "previous"));
        Assert.Equal("http://localhost/opds/v1.2/libraries/1", Href(second, "first"));
        Assert.Equal("5", last.Root!.Element(OpenSearch + "startIndex")!.Value);
        Assert.Single(last.Root!.Elements(AtomNs + "entry"));
        Assert.Null(Href(last, "next"));
    }

    [Fact]
    public async Task Text_is_escaped_and_invalid_characters_are_dropped()
    {
        await host.SeedAsync(db =>
        {
            var library = db.Libraries.Single(l => l.Name == "Fiction");
            var book = Seed.Book(db, library, "Tom & Jerry <\"Live\"> \u0001\u0007", 7);
            book.Description = "<p>Bold &amp; <b>brave</b></p>";
            return Task.CompletedTask;
        });

        using var response = await host.Client.GetAsync(new Uri("/opds/v1.2/libraries/1", UriKind.Relative), Token);
        var body = await response.Content.ReadAsStringAsync(Token);
        var entry = XDocument.Parse(body).Root!.Elements(AtomNs + "entry").Single(e => e.Element(AtomNs + "title")!.Value.StartsWith("Tom", StringComparison.Ordinal));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Tom & Jerry <\"Live\"> ", entry.Element(AtomNs + "title")!.Value);
        Assert.Equal("<p>Bold &amp; <b>brave</b></p>", entry.Element(AtomNs + "content")!.Value);
        Assert.Contains("Tom &amp; Jerry &lt;\"Live\"&gt;", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/opds/v1.2/libraries/2")]
    [InlineData("/opds/v1.2/publications/3")]
    public async Task Forbidden_users_cannot_read_atom_feeds_or_entries(string path)
    {
        host.Access.LibraryIds = new HashSet<int> { 1 };
        using var forbidden = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);
        host.Access.IsAnonymous = true;
        using var anonymous = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task Hidden_libraries_are_left_out_of_atom_navigation_exactly_as_in_json()
    {
        host.Access.LibraryIds = new HashSet<int> { 1 };

        using var json = await GetAsync(host, "/opds/v2/tags");
        var atom = await GetXmlAsync(host, "/opds/v1.2/tags");
        var expected = json.RootElement.GetProperty("navigation").EnumerateArray().Select(n => n.GetProperty("title").GetString()).ToList();

        Assert.Equal(expected, atom.Root!.Elements(AtomNs + "entry").Select(e => e.Element(AtomNs + "title")!.Value));
        Assert.DoesNotContain(atom.Root!.Elements(AtomNs + "entry"), e => e.Element(AtomNs + "title")!.Value == "Hidden");
    }

    [Fact]
    public async Task Empty_atom_feeds_fall_back_to_a_start_entry()
    {
        var feed = await GetXmlAsync(host, "/opds/v1.2/search?query=zzzzzz");
        var entry = Assert.Single(feed.Root!.Elements(AtomNs + "entry"));

        Assert.Equal("http://localhost/opds/v1.2", (string?)AtomLinks(entry).First().Attribute("href"));
        Assert.Equal("0", feed.Root!.Element(OpenSearch + "totalResults")!.Value);
    }

    internal static IEnumerable<XElement> AtomLinks(XElement element) => element.Elements(AtomNs + "link");

    internal static async Task<XDocument> GetXmlAsync(OpdsTestHost host, string path)
    {
        using var response = await host.Client.GetAsync(new Uri(path, UriKind.RelativeOrAbsolute), Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return XDocument.Parse(await response.Content.ReadAsStringAsync(Token));
    }

    private static string? Href(XDocument document, string rel) =>
        AtomLinks(document.Root!).Where(l => (string?)l.Attribute("rel") == rel).Select(l => (string?)l.Attribute("href")).FirstOrDefault();

    private static string Facet(string group, string title, string? count, bool active, string href) =>
        string.Join('|', group, title, count ?? "-", active ? "active" : "inactive", href);
}
