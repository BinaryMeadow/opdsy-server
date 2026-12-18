using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class CollectionEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";

    private static readonly int[] UnknownPublication = [9999];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Administrators_curate_collections_that_readers_browse_over_opds()
    {
        using var books = new TestDirectory("opdsy-collections-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (dune, emma) = await WaitForPublicationsAsync(admin);

        using var created = await admin.PostAsJsonAsync(Path("/api/admin/collections"), new { name = " Staff picks ", description = "Our favourites" }, Token);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await JsonAsync(created)).RootElement.GetProperty("id").GetInt32();
        var collection = $"/api/admin/collections/{id}";
        Assert.Equal(collection, created.Headers.Location!.OriginalString);

        using (var added = await admin.PostAsJsonAsync(Path(collection + "/items"), new { publicationIds = new[] { dune, emma, dune } }, Token))
        {
            Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        }

        using (var reordered = await admin.PutAsJsonAsync(Path(collection + "/items"), new { publicationIds = new[] { emma, dune } }, Token))
        {
            using var body = await JsonAsync(reordered);
            Assert.Equal([emma, dune], body.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("publicationId").GetInt32()));
        }

        using var list = await JsonAsync(await admin.GetAsync(Path("/api/admin/collections?q=staff"), Token));
        var summary = list.RootElement.GetProperty("items")[0];
        Assert.Equal("Staff picks", summary.GetProperty("name").GetString());
        Assert.Equal(2, summary.GetProperty("itemCount").GetInt32());
        Assert.Equal(emma, summary.GetProperty("coverPublicationId").GetInt32());

        using var containing = await JsonAsync(await admin.GetAsync(Path($"/api/admin/publications/{dune}/collections"), Token));
        Assert.Equal(id, containing.RootElement[0].GetProperty("id").GetInt32());

        using var feed = await JsonAsync(await admin.GetAsync(Path($"/opds/v2/collections/{id}"), Token));
        Assert.Equal(["Emma", "Dune"], feed.RootElement.GetProperty("publications").EnumerateArray().Select(p => p.GetProperty("metadata").GetProperty("title").GetString()));

        using (var removed = await admin.DeleteAsync(Path($"{collection}/items/{emma}"), Token))
        {
            using var body = await JsonAsync(removed);
            var item = Assert.Single(body.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(0, item.GetProperty("position").GetInt32());
        }

        using (var deleted = await admin.DeleteAsync(Path(collection), Token))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        var audit = await admin.GetStringAsync(Path("/api/admin/audit"), Token);
        Assert.Contains("collection.created", audit, StringComparison.Ordinal);
        Assert.Contains("collection.updated", audit, StringComparison.Ordinal);
        Assert.Contains("collection.deleted", audit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Invalid_collection_requests_return_problem_details()
    {
        using var books = new TestDirectory("opdsy-collections-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (dune, emma) = await WaitForPublicationsAsync(admin);
        using var created = await admin.PostAsJsonAsync(Path("/api/admin/collections"), new { name = "Picks" }, Token);
        var id = (await JsonAsync(created)).RootElement.GetProperty("id").GetInt32();
        await admin.PostAsJsonAsync(Path($"/api/admin/collections/{id}/items"), new { publicationIds = new[] { dune } }, Token);

        using var blank = await admin.PostAsJsonAsync(Path("/api/admin/collections"), new { name = " " }, Token);
        using var duplicate = await admin.PostAsJsonAsync(Path("/api/admin/collections"), new { name = "PICKS" }, Token);
        using var unknown = await admin.PostAsJsonAsync(Path($"/api/admin/collections/{id}/items"), new { publicationIds = UnknownPublication }, Token);
        using var partial = await admin.PutAsJsonAsync(Path($"/api/admin/collections/{id}/items"), new { publicationIds = new[] { emma } }, Token);
        using var missing = await admin.GetAsync(Path("/api/admin/collections/9999"), Token);
        using var notMember = await admin.DeleteAsync(Path($"/api/admin/collections/{id}/items/{emma}"), Token);

        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Contains("Publication 9999 does not exist.", await unknown.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, partial.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, notMember.StatusCode);
        Assert.Equal("application/problem+json", duplicate.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Administrators_add_every_matching_publication_to_a_collection()
    {
        using var books = new TestDirectory("opdsy-collections-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (dune, emma) = await WaitForPublicationsAsync(admin);
        using var created = await admin.PostAsJsonAsync(Path("/api/admin/collections"), new { name = "Everything" }, Token);
        var items = $"/api/admin/collections/{(await JsonAsync(created)).RootElement.GetProperty("id").GetInt32()}/items";

        Assert.Equal([dune], await IdsAsync(admin, "/api/admin/publications?author=herbert"));
        Assert.Equal([dune], await IdsAsync(admin, "/api/admin/publications?series=chronicles"));
        Assert.Empty(await IdsAsync(admin, "/api/admin/publications?author=dune"));

        using (var first = await JsonAsync(await admin.PostAsJsonAsync(Path(items + "/matching"), new { author = "austen" }, Token)))
        {
            Assert.Equal(1, first.RootElement.GetProperty("matched").GetInt32());
            Assert.Equal(1, first.RootElement.GetProperty("added").GetInt32());
        }

        using (var all = await JsonAsync(await admin.PostAsJsonAsync(Path(items + "/matching"), new { }, Token)))
        {
            Assert.Equal(2, all.RootElement.GetProperty("matched").GetInt32());
            Assert.Equal(1, all.RootElement.GetProperty("added").GetInt32());
            Assert.Equal([emma, dune], all.RootElement.GetProperty("collection").GetProperty("items").EnumerateArray().Select(i => i.GetProperty("publicationId").GetInt32()));
        }

        using var badStatus = await admin.PostAsJsonAsync(Path(items + "/matching"), new { status = "nope" }, Token);
        using var missing = await admin.PostAsJsonAsync(Path("/api/admin/collections/9999/items/matching"), new { }, Token);
        Assert.Equal(HttpStatusCode.BadRequest, badStatus.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Collection_endpoints_require_an_administrator()
    {
        using var books = new TestDirectory("opdsy-collections-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForPublicationsAsync(admin);
        using (var user = await admin.PostAsJsonAsync(Path("/api/admin/users"), new { userName = "reader", password = "reader password 1", role = "reader" }, Token))
        {
            Assert.Equal(HttpStatusCode.Created, user.StatusCode);
        }

        using var reader = factory.CreateClient("reader", "reader password 1");
        using var list = await reader.GetAsync(Path("/api/admin/collections"), Token);
        using var create = await reader.PostAsJsonAsync(Path("/api/admin/collections"), new { name = "Mine" }, Token);

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task Every_user_sees_only_their_own_collections()
    {
        using var books = new TestDirectory("opdsy-collections-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (dune, emma) = await WaitForPublicationsAsync(admin);
        using (var user = await admin.PostAsJsonAsync(Path("/api/admin/users"), new { userName = "reader", password = "reader password 1", role = "reader" }, Token))
        {
            Assert.Equal(HttpStatusCode.Created, user.StatusCode);
        }

        using (var created = await admin.PostAsJsonAsync(Path("/api/admin/collections"), new { name = "Staff picks" }, Token))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        using var reader = factory.CreateClient("reader", "reader password 1");
        var uid = Guid.NewGuid();
        using var put = await reader.PutAsJsonAsync(
            Path($"/opds/v2/me/collections/{uid}"),
            new { name = "Holiday", updatedAt = DateTimeOffset.UtcNow, items = new[] { new { publicationId = emma, position = 0 }, new { publicationId = dune, position = 1 } } },
            Token);
        using var readerFeed = await JsonAsync(await reader.GetAsync(Path("/opds/v2/collections"), Token));
        using var readerSync = await JsonAsync(await reader.GetAsync(Path("/opds/v2/me/collections"), Token));
        using var adminList = await JsonAsync(await admin.GetAsync(Path("/api/admin/collections"), Token));
        using var adminSync = await JsonAsync(await admin.GetAsync(Path("/opds/v2/me/collections"), Token));

        Assert.Equal(HttpStatusCode.Created, put.StatusCode);
        Assert.Equal(["Holiday"], readerFeed.RootElement.GetProperty("navigation").EnumerateArray().Select(n => n.GetProperty("title").GetString()));
        var synced = Assert.Single(readerSync.RootElement.GetProperty("collections").EnumerateArray());
        Assert.Equal(uid, synced.GetProperty("id").GetGuid());
        Assert.Equal([emma, dune], synced.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("publicationId").GetInt32()));
        Assert.Equal(["Staff picks"], adminList.RootElement.GetProperty("items").EnumerateArray().Select(c => c.GetProperty("name").GetString()));
        Assert.Equal(["Staff picks"], adminSync.RootElement.GetProperty("collections").EnumerateArray().Select(c => c.GetProperty("name").GetString()));
    }

    private static Uri Path(string path) => new(path, UriKind.Relative);

    private static async Task<int[]> IdsAsync(HttpClient client, string path)
    {
        using var body = await JsonAsync(await client.GetAsync(Path(path), Token));
        return [.. body.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetInt32())];
    }

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage response)
    {
        using (response)
        {
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        }
    }

    private static OpdsyServerFactory CreateServer(TestDirectory books)
    {
        Directory.CreateDirectory(books.Combine("library"));
        var dune = new EpubBuilder { Title = "Dune", CalibreSeries = ("Dune Chronicles", "1") };
        dune.Authors[0] = new EpubAuthor("Frank Herbert");
        dune.WriteTo(books.Combine("library", "dune.epub"));
        var emma = new EpubBuilder { Title = "Emma" };
        emma.Authors[0] = new EpubAuthor("Jane Austen");
        emma.WriteTo(books.Combine("library", "emma.epub"));
        return new OpdsyServerFactory(new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Books",
            ["Opdsy:Libraries:0:Path"] = "library",
        });
    }

    private static async Task<(int Dune, int Emma)> WaitForPublicationsAsync(HttpClient client)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            using var response = await client.GetAsync(Path("/api/admin/publications"), Token);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
                var items = body.RootElement.GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("title").GetString()!, i => i.GetProperty("id").GetInt32());
                if (items.TryGetValue("Dune", out var dune) && items.TryGetValue("Emma", out var emma))
                {
                    return (dune, emma);
                }
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The library was not scanned in time.");
    }
}
