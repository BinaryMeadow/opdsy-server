using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class CollectionEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";
    private const string ReaderPassword = "reader password 1";

    private const string Root = "/api/library/collections";

    private static readonly int[] UnknownPublication = [9999];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Readers_manage_their_own_collections_in_the_web_library()
    {
        using var books = new TestDirectory("opdsy-collections-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (dune, emma) = await WaitForPublicationsAsync(admin);
        using var opds = await CreateReaderAsync(factory, admin);
        using var reader = await SignInAsync(factory, "reader", ReaderPassword);

        using var created = await reader.PostAsJsonAsync(Path(Root), new { name = " Holiday reads ", description = "Beach", publicationIds = new[] { dune } }, Token);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await JsonAsync(created)).RootElement.GetProperty("id").GetInt32();
        var collection = $"{Root}/{id}";
        Assert.Equal(collection, created.Headers.Location!.OriginalString);

        using (var added = await JsonAsync(await reader.PostAsJsonAsync(Path(collection + "/items"), new { publicationIds = new[] { emma, dune } }, Token)))
        {
            Assert.Equal(1, added.RootElement.GetProperty("changed").GetInt32());
            Assert.Equal(2, added.RootElement.GetProperty("collection").GetProperty("count").GetInt32());
        }

        using (var reordered = await reader.PutAsJsonAsync(Path(collection + "/items/order"), new { publicationIds = new[] { emma, dune } }, Token))
        {
            Assert.Equal(HttpStatusCode.OK, reordered.StatusCode);
        }

        Assert.Equal([emma, dune], await ItemIdsAsync(reader, collection));
        Assert.Equal([dune, emma], await ItemIdsAsync(reader, collection + "?order=title"));

        using (var renamed = await JsonAsync(await reader.PatchAsJsonAsync(Path(collection), new { name = "Summer", description = "", showOnHome = true }, Token)))
        {
            Assert.Equal("Summer", renamed.RootElement.GetProperty("name").GetString());
            Assert.Equal(JsonValueKind.Null, renamed.RootElement.GetProperty("description").ValueKind);
            Assert.Equal(0, renamed.RootElement.GetProperty("homeOrder").GetInt32());
        }

        using (var home = await JsonAsync(await reader.GetAsync(Path("/api/library/home"), Token)))
        {
            var shelf = home.RootElement.GetProperty("shelves").EnumerateArray().Single(s => s.GetProperty("key").GetString() == "collection");
            Assert.Equal("Summer", shelf.GetProperty("title").GetString());
            Assert.Equal(id, shelf.GetProperty("collectionId").GetInt32());
        }

        using (var memberships = await JsonAsync(await reader.GetAsync(Path($"/api/library/publications/{emma}/collections"), Token)))
        {
            var membership = Assert.Single(memberships.RootElement.EnumerateArray());
            Assert.True(membership.GetProperty("contains").GetBoolean());
        }

        using var feed = await JsonAsync(await opds.GetAsync(Path($"/opds/v2/collections/{id}"), Token));
        Assert.Equal(["Emma", "Dune"], feed.RootElement.GetProperty("publications").EnumerateArray().Select(p => p.GetProperty("metadata").GetProperty("title").GetString()));

        using (var removed = await JsonAsync(await reader.DeleteAsync(Path($"{collection}/items/{emma}"), Token)))
        {
            Assert.Equal(1, removed.RootElement.GetProperty("collection").GetProperty("count").GetInt32());
        }

        using (var deleted = await reader.DeleteAsync(Path(collection), Token))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        using var list = await JsonAsync(await reader.GetAsync(Path(Root), Token));
        using var sync = await JsonAsync(await opds.GetAsync(Path("/opds/v2/me/collections"), Token));
        Assert.Empty(list.RootElement.EnumerateArray());
        var tombstone = Assert.Single(sync.RootElement.GetProperty("collections").EnumerateArray());
        Assert.NotEqual(JsonValueKind.Null, tombstone.GetProperty("deletedAt").ValueKind);
    }

    [Fact]
    public async Task Invalid_collection_requests_return_problem_details()
    {
        using var books = new TestDirectory("opdsy-collections-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (dune, emma) = await WaitForPublicationsAsync(admin);
        using var web = await SignInAsync(factory, Admin, AdminPassword);
        using var created = await web.PostAsJsonAsync(Path(Root), new { name = "Picks", publicationIds = new[] { dune } }, Token);
        var id = (await JsonAsync(created)).RootElement.GetProperty("id").GetInt32();

        using var blank = await web.PostAsJsonAsync(Path(Root), new { name = " " }, Token);
        using var longName = await web.PostAsJsonAsync(Path(Root), new { name = new string('a', 61) }, Token);
        using var longDescription = await web.PostAsJsonAsync(Path(Root), new { name = "Long", description = new string('a', 281) }, Token);
        using var duplicate = await web.PostAsJsonAsync(Path(Root), new { name = "PICKS" }, Token);
        using var unknown = await web.PostAsJsonAsync(Path($"{Root}/{id}/items"), new { publicationIds = UnknownPublication }, Token);
        using var foreignOrder = await web.PutAsJsonAsync(Path($"{Root}/{id}/items/order"), new { publicationIds = new[] { emma } }, Token);
        using var badOrder = await web.GetAsync(Path($"{Root}/{id}?order=random"), Token);
        using var missing = await web.GetAsync(Path($"{Root}/9999"), Token);

        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longName.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longDescription.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("application/problem+json", duplicate.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, foreignOrder.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badOrder.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task The_admin_collection_api_is_gone()
    {
        using var books = new TestDirectory("opdsy-collections-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForPublicationsAsync(admin);

        using var list = await admin.GetAsync(Path("/api/admin/collections"), Token);

        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);
    }

    [Fact]
    public async Task Every_user_sees_only_their_own_collections()
    {
        using var books = new TestDirectory("opdsy-collections-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (dune, emma) = await WaitForPublicationsAsync(admin);
        using var opds = await CreateReaderAsync(factory, admin);
        using var reader = await SignInAsync(factory, "reader", ReaderPassword);
        using var adminWeb = await SignInAsync(factory, Admin, AdminPassword);

        int adminCollection;
        using (var created = await adminWeb.PostAsJsonAsync(Path(Root), new { name = "Staff picks", showOnHome = true, publicationIds = new[] { dune } }, Token))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            adminCollection = (await JsonAsync(created)).RootElement.GetProperty("id").GetInt32();
        }

        var uid = Guid.NewGuid();
        using var put = await opds.PutAsJsonAsync(
            Path($"/opds/v2/me/collections/{uid}"),
            new { name = "Holiday", updatedAt = DateTimeOffset.UtcNow, items = new[] { new { publicationId = emma, position = 0 }, new { publicationId = dune, position = 1 } } },
            Token);
        using var sameName = await reader.PostAsJsonAsync(Path(Root), new { name = "Staff picks" }, Token);
        using var foreignGet = await reader.GetAsync(Path($"{Root}/{adminCollection}"), Token);
        using var foreignRename = await reader.PatchAsJsonAsync(Path($"{Root}/{adminCollection}"), new { name = "Mine now" }, Token);
        using var foreignDelete = await reader.DeleteAsync(Path($"{Root}/{adminCollection}"), Token);
        using var foreignHome = await reader.PutAsJsonAsync(Path($"{Root}/home"), new { ids = new[] { adminCollection } }, Token);
        using var readerList = await JsonAsync(await reader.GetAsync(Path(Root), Token));
        using var readerSync = await JsonAsync(await opds.GetAsync(Path("/opds/v2/me/collections"), Token));
        using var adminList = await JsonAsync(await adminWeb.GetAsync(Path(Root), Token));

        Assert.Equal(HttpStatusCode.Created, put.StatusCode);
        Assert.Equal(HttpStatusCode.Created, sameName.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreignGet.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreignRename.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreignDelete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreignHome.StatusCode);
        Assert.Equal(["Holiday", "Staff picks"], readerList.RootElement.EnumerateArray().Select(c => c.GetProperty("name").GetString()));
        Assert.Equal(2, readerSync.RootElement.GetProperty("collections").GetArrayLength());
        Assert.Equal(["Staff picks"], adminList.RootElement.EnumerateArray().Select(c => c.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task Arranging_home_sets_the_order_of_collection_shelves()
    {
        using var books = new TestDirectory("opdsy-collections-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (dune, emma) = await WaitForPublicationsAsync(admin);
        using var web = await SignInAsync(factory, Admin, AdminPassword);
        var first = await CreateAsync(web, "First", dune);
        var second = await CreateAsync(web, "Second", emma);
        var third = await CreateAsync(web, "Third", emma);

        using var arranged = await JsonAsync(await web.PutAsJsonAsync(Path($"{Root}/home"), new { ids = new[] { third, first } }, Token));
        using var home = await JsonAsync(await web.GetAsync(Path("/api/library/home"), Token));

        var byId = arranged.RootElement.EnumerateArray().ToDictionary(c => c.GetProperty("id").GetInt32());
        Assert.False(byId[second].GetProperty("showOnHome").GetBoolean());
        Assert.Equal(0, byId[third].GetProperty("homeOrder").GetInt32());
        Assert.Equal(1, byId[first].GetProperty("homeOrder").GetInt32());
        Assert.Equal(
            ["Third", "First"],
            home.RootElement.GetProperty("shelves").EnumerateArray().Where(s => s.GetProperty("key").GetString() == "collection").Select(s => s.GetProperty("title").GetString()));
    }

    private static Uri Path(string path) => new(path, UriKind.Relative);

    private static async Task<HttpClient> CreateReaderAsync(OpdsyServerFactory factory, HttpClient admin)
    {
        using (var user = await admin.PostAsJsonAsync(Path("/api/admin/users"), new { userName = "reader", password = ReaderPassword, role = "reader" }, Token))
        {
            Assert.Equal(HttpStatusCode.Created, user.StatusCode);
        }

        return factory.CreateClient("reader", ReaderPassword);
    }

    private static async Task<HttpClient> SignInAsync(OpdsyServerFactory factory, string userName, string password)
    {
        var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(Path("/api/session"), new { userName, password }, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    private static async Task<int> CreateAsync(HttpClient client, string name, int publicationId)
    {
        using var created = await client.PostAsJsonAsync(Path(Root), new { name, publicationIds = new[] { publicationId } }, Token);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await JsonAsync(created)).RootElement.GetProperty("id").GetInt32();
    }

    private static async Task<int[]> ItemIdsAsync(HttpClient client, string path)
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
