using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Opdsy.Server.Data.Entities;
using static Opdsy.Server.Opds.Tests.AtomFeedTests;
using static Opdsy.Server.Opds.Tests.PaginationTests;

namespace Opdsy.Server.Opds.Tests;

public sealed class FolderFeedTests : IAsyncLifetime
{
    private const string Acquisition = "application/atom+xml;profile=opds-catalog;kind=acquisition";
    private const string Navigation = "application/atom+xml;profile=opds-catalog;kind=navigation";

    private OpdsTestHost host = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        host = await OpdsTestHost.StartAsync(pageSize: 2);
        await host.SeedAsync(db =>
        {
            var shelf = Seed.Library(db, "Shelf", host.Directory.Combine("books", "shelf"));
            var other = Seed.Library(db, "Other", host.Directory.Combine("books", "other"));
            Place(Seed.Book(db, shelf, "Loose Leaf", 1), "");
            Place(Seed.Book(db, shelf, "Rocket Garden", 2), "Fiction");
            Place(Seed.Book(db, shelf, "Orbit Tea", 3), "Fiction/Space");
            Place(Seed.Book(db, shelf, "Comet Lane", 4), "Fiction/Space");
            Place(Seed.Book(db, shelf, "Moon Harbour", 5), "Fiction/Space");
            Place(Seed.Book(db, shelf, "Field Notes", 6), "Non fiction & more %");
            var gone = Seed.Book(db, shelf, "Gone", 7);
            Place(gone, "Gone");
            gone.Files.First().IsMissing = true;
            Seed.Book(db, shelf, "Unindexed", 8);
            Place(Seed.Book(db, other, "Elsewhere", 9), "Hidden");
            return Task.CompletedTask;
        });
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    [Fact]
    public async Task Folders_feed_lists_each_library_with_its_indexed_publications()
    {
        using var json = await GetAsync(host, "/opds/v2/folders");
        var entries = json.RootElement.GetProperty("navigation").EnumerateArray().ToList();
        var atom = await GetXmlAsync(host, "/opds/v1.2/folders");
        var atomEntries = atom.Root!.Elements(AtomNs + "entry").ToList();

        Assert.Equal(["Other", "Shelf"], entries.Select(e => e.GetProperty("title").GetString()));
        Assert.Equal([1, 6], entries.Select(Count));
        Assert.Equal("http://localhost/opds/v2/libraries/1/folders", entries[1].GetProperty("href").GetString());
        Assert.Equal([1, 6], atomEntries.Select(AtomCount));
        Assert.Equal(Acquisition, (string?)Subsection(atomEntries[1]).Attribute("type"));
    }

    [Fact]
    public async Task Root_lists_folders_and_atom_kind_is_navigation()
    {
        using var root = await GetAsync(host, "/opds/v2");
        var folders = root.RootElement.GetProperty("navigation").EnumerateArray().Single(n => n.GetProperty("title").GetString() == "Folders");
        using var response = await host.Client.GetAsync(new Uri("/opds/v1.2/folders", UriKind.Relative), Token);

        Assert.Equal("http://localhost/opds/v2/folders", folders.GetProperty("href").GetString());
        Assert.Equal(Navigation, response.Content.Headers.ContentType!.ToString().Replace(" ", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Library_folder_shows_subfolders_with_recursive_counts_and_its_own_publications()
    {
        using var json = await GetAsync(host, "/opds/v2/libraries/1/folders");
        var navigation = json.RootElement.GetProperty("navigation").EnumerateArray().ToList();
        var publications = json.RootElement.GetProperty("publications").EnumerateArray().ToList();

        Assert.Equal("Shelf", json.RootElement.GetProperty("metadata").GetProperty("title").GetString());
        Assert.Equal(["Fiction", "Non fiction & more %"], navigation.Select(n => n.GetProperty("title").GetString()));
        Assert.Equal([4, 1], navigation.Select(Count));
        Assert.Equal("http://localhost/opds/v2/libraries/1/folders/Non%20fiction%20%26%20more%20%25", navigation[1].GetProperty("href").GetString());
        Assert.Equal(["Loose Leaf"], publications.Select(p => p.GetProperty("metadata").GetProperty("title").GetString()));
    }

    [Fact]
    public async Task Escaped_and_nested_folders_resolve()
    {
        using var escaped = await GetAsync(host, "/opds/v2/libraries/1/folders/Non%20fiction%20%26%20more%20%25");
        using var nested = await GetAsync(host, "/opds/v2/libraries/1/folders/Fiction/Space");

        Assert.Equal("Field Notes", escaped.RootElement.GetProperty("publications")[0].GetProperty("metadata").GetProperty("title").GetString());
        Assert.Equal("Space", nested.RootElement.GetProperty("metadata").GetProperty("title").GetString());
        Assert.Equal(3, nested.RootElement.GetProperty("metadata").GetProperty("numberOfItems").GetInt32());
        Assert.False(nested.RootElement.TryGetProperty("navigation", out _));
    }

    [Fact]
    public async Task Subfolders_appear_only_on_the_first_page()
    {
        using var first = await GetAsync(host, "/opds/v2/libraries/1/folders/Fiction");
        var next = first.RootElement.GetProperty("links").EnumerateArray().FirstOrDefault(l => l.GetProperty("rel").GetString() == "next");
        using var space = await GetAsync(host, "/opds/v2/libraries/1/folders/Fiction/Space");
        var after = space.RootElement.GetProperty("links").EnumerateArray().Single(l => l.GetProperty("rel").GetString() == "next").GetProperty("href").GetString()!;
        using var second = await GetAsync(host, after);

        Assert.Equal(JsonValueKind.Undefined, next.ValueKind);
        Assert.Equal("Space", first.RootElement.GetProperty("navigation")[0].GetProperty("title").GetString());
        Assert.False(second.RootElement.TryGetProperty("navigation", out _));
        Assert.Single(second.RootElement.GetProperty("publications").EnumerateArray());
    }

    [Fact]
    public async Task Json_and_atom_folder_trees_have_the_same_counts()
    {
        var jsonTree = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var atomTree = new SortedDictionary<string, int>(StringComparer.Ordinal);
        await CrawlJsonAsync("http://localhost/opds/v2/libraries/1/folders", "", jsonTree);
        await CrawlAtomAsync("http://localhost/opds/v1.2/libraries/1/folders", "", atomTree);

        Assert.Equal(jsonTree, atomTree);
        Assert.Equal(["", "Fiction", "Fiction/Space", "Non fiction & more %"], jsonTree.Keys);
        Assert.Equal(1, jsonTree["Fiction"]);
        Assert.Equal(3, jsonTree["Fiction/Space"]);
    }

    [Theory]
    [InlineData("/opds/v2/libraries/1/folders/Nowhere")]
    [InlineData("/opds/v2/libraries/1/folders/Gone")]
    [InlineData("/opds/v2/libraries/9/folders")]
    [InlineData("/opds/v1.2/libraries/1/folders/Nowhere")]
    public async Task Unknown_folders_are_not_found(string path)
    {
        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Inaccessible_libraries_are_hidden_and_forbidden()
    {
        host.Access.LibraryIds = new HashSet<int> { 1 };
        using var folders = await GetAsync(host, "/opds/v2/folders");
        using var response = await host.Client.GetAsync(new Uri("/opds/v2/libraries/2/folders", UriKind.Relative), Token);

        Assert.Equal(["Shelf"], folders.RootElement.GetProperty("navigation").EnumerateArray().Select(e => e.GetProperty("title").GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task CrawlJsonAsync(string href, string path, SortedDictionary<string, int> tree)
    {
        using var feed = await GetAsync(host, href);
        tree[path] = feed.RootElement.GetProperty("metadata").GetProperty("numberOfItems").GetInt32();
        if (!feed.RootElement.TryGetProperty("navigation", out var navigation))
        {
            return;
        }

        foreach (var entry in navigation.EnumerateArray().Where(n => !n.TryGetProperty("rel", out _)))
        {
            var child = (path.Length == 0 ? "" : path + "/") + entry.GetProperty("title").GetString();
            await CrawlJsonAsync(entry.GetProperty("href").GetString()!, child, tree);
            Assert.True(Count(entry) >= tree[child]);
        }
    }

    private async Task CrawlAtomAsync(string href, string path, SortedDictionary<string, int> tree)
    {
        var feed = await GetXmlAsync(host, href);
        tree[path] = int.Parse(feed.Root!.Element(OpenSearch + "totalResults")!.Value, System.Globalization.CultureInfo.InvariantCulture);
        foreach (var entry in feed.Root.Elements(AtomNs + "entry").Where(e => e.Elements(AtomNs + "link").Any(l => (string?)l.Attribute("rel") == "subsection")))
        {
            var child = (path.Length == 0 ? "" : path + "/") + entry.Element(AtomNs + "title")!.Value;
            await CrawlAtomAsync((string)Subsection(entry).Attribute("href")!, child, tree);
            Assert.True(AtomCount(entry) >= tree[child]);
        }
    }

    private static void Place(Publication publication, string folder) => publication.Files.First().FolderPath = folder;

    private static int Count(JsonElement entry) => entry.GetProperty("properties").GetProperty("numberOfItems").GetInt32();

    private static XElement Subsection(XElement entry) => entry.Elements(AtomNs + "link").Single(l => (string?)l.Attribute("rel") == "subsection");

    private static int AtomCount(XElement entry) => int.Parse((string)Subsection(entry).Attribute(AtomFeedTests.Thread + "count")!, System.Globalization.CultureInfo.InvariantCulture);
}
