using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class WebLibraryEndpointTests
{
    private const string Admin = "admin";
    private static readonly string[] JaneWriterBooks = ["Dune", "Emma", "Persuasion"];
    private const string AdminPassword = "correct horse battery";
    private const string Reader = "bob";
    private const string ReaderPassword = "bob's long secret phrase";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reader_sessions_browse_only_the_libraries_they_can_access()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var ids = await PrepareAsync(admin);
        using var reader = await SignInAsync(factory, Reader, ReaderPassword);

        using var list = await JsonAsync(await reader.GetAsync(Path("/api/library/publications?sort=title"), Token));
        Assert.Equal(["Dune", "Emma"], list.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()));
        Assert.Equal(2, list.RootElement.GetProperty("total").GetInt32());

        using var home = await JsonAsync(await reader.GetAsync(Path("/api/library/home"), Token));
        var shelves = home.RootElement.GetProperty("shelves").EnumerateArray().ToList();
        Assert.DoesNotContain(shelves, s => s.GetProperty("title").GetString() == "Private");
        Assert.DoesNotContain("Secret", home.RootElement.GetRawText(), StringComparison.Ordinal);

        using var facets = await JsonAsync(await reader.GetAsync(Path("/api/library/facets"), Token));
        Assert.Equal(["Books"], facets.RootElement.GetProperty("libraries").EnumerateArray().Select(l => l.GetProperty("label").GetString()));

        using var searched = await JsonAsync(await reader.GetAsync(Path("/api/library/publications?q=secret"), Token));
        Assert.Equal(0, searched.RootElement.GetProperty("total").GetInt32());

        using var secret = await reader.GetAsync(Path($"/api/library/publications/{ids["Secret"]}"), Token);
        Assert.Equal(HttpStatusCode.Forbidden, secret.StatusCode);
        using var secretEpub = await reader.GetAsync(Path($"/api/library/publications/{ids["Secret"]}/epub"), Token);
        Assert.Equal(HttpStatusCode.Forbidden, secretEpub.StatusCode);

        using var detail = await JsonAsync(await reader.GetAsync(Path($"/api/library/publications/{ids["Dune"]}"), Token));
        Assert.True(detail.RootElement.GetProperty("readers").GetProperty("epub").GetBoolean());
        Assert.Equal("epub", detail.RootElement.GetProperty("card").GetProperty("kind").GetString());

        using var adminApi = await reader.GetAsync(Path("/api/admin/users"), Token);
        Assert.Equal(HttpStatusCode.Forbidden, adminApi.StatusCode);

        using var adminSession = await SignInAsync(factory, Admin, AdminPassword);
        using var adminSees = await JsonAsync(await adminSession.GetAsync(Path("/api/library/publications"), Token));
        Assert.Equal(3, adminSees.RootElement.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Cards_carry_ratings_and_sort_by_rating()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var ids = await PrepareAsync(admin);
        using (var edit = await admin.PutAsJsonAsync(Path($"/api/admin/publications/{ids["Emma"]}/metadata"), new { rating = new { value = 4.5, count = 10, source = "Test" } }, Token))
        {
            Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        }

        using var reader = await SignInAsync(factory, Reader, ReaderPassword);
        using var best = await JsonAsync(await reader.GetAsync(Path("/api/library/publications?sort=rating"), Token));
        using var worst = await JsonAsync(await reader.GetAsync(Path("/api/library/publications?sort=rating&order=asc"), Token));

        var items = best.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["Emma", "Dune"], items.Select(i => i.GetProperty("title").GetString()));
        var rating = items[0].GetProperty("rating");
        Assert.Equal(4.5, rating.GetProperty("value").GetDouble());
        Assert.Equal(10, rating.GetProperty("count").GetInt32());
        Assert.Equal("Test", rating.GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("rating").ValueKind);
        Assert.Equal(["Dune", "Emma"], worst.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()));
    }

    [Fact]
    public async Task Recommendations_pick_unread_well_rated_books_with_reasons_and_variety()
    {
        using var books = new TestDirectory("opdsy-web-");
        WriteBook(books, "Foundation", "Isaac Asimov", ("Foundation", "1"));
        WriteBook(books, "Foundation and Empire", "Isaac Asimov", ("Foundation", "2"));
        WriteBook(books, "Second Foundation", "Isaac Asimov", ("Foundation", "3"));
        WriteBook(books, "Neuromancer", "William Gibson");
        WriteBook(books, "Count Zero", "William Gibson");
        WriteBook(books, "Persuasion", "Jane Writer");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var ids = await PrepareAsync(admin);
        foreach (var title in new[] { "Foundation", "Foundation and Empire", "Second Foundation", "Neuromancer", "Count Zero", "Persuasion" })
        {
            ids[title] = await WaitForTitleAsync(admin, title);
        }

        foreach (var (title, value) in new[] { ("Dune", 4.9), ("Emma", 4.5), ("Persuasion", 4.7), ("Secret", 5.0), ("Neuromancer", 4.8), ("Count Zero", 4.1), ("Second Foundation", 4.9), ("Foundation", 5.0) })
        {
            int? count = title == "Foundation" ? 1 : 500;
            using var edit = await admin.PutAsJsonAsync(Path($"/api/admin/publications/{ids[title]}/metadata"), new { rating = new { value, count } }, Token);
            Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        }

        using var reader = await SignInAsync(factory, Reader, ReaderPassword);
        var fresh = await RecommendationsAsync(reader);
        Assert.InRange(fresh.Count, 1, 6);
        Assert.All(fresh.Values, reasons => Assert.Contains("rating", reasons));
        Assert.DoesNotContain("Secret", fresh.Keys);
        Assert.DoesNotContain("Foundation", fresh.Keys);
        Assert.Equal(2, fresh.Keys.Count(JaneWriterBooks.Contains));
        Assert.Contains("Neuromancer", fresh.Keys);

        await ProgressAsync(reader, ids["Foundation"], 1);
        await ProgressAsync(reader, ids["Neuromancer"], 0.3);
        var later = await RecommendationsAsync(reader);
        Assert.Equal(["series:Foundation", "author:Isaac Asimov"], later["Foundation and Empire"]);
        Assert.DoesNotContain("Second Foundation", later.Keys);
        Assert.DoesNotContain("Foundation", later.Keys);
        Assert.DoesNotContain("Neuromancer", later.Keys);
        Assert.Equal(["rating"], later["Count Zero"]);
    }

    private static void WriteBook(TestDirectory books, string title, string author, (string Name, string Index)? series = null)
    {
        var builder = new EpubBuilder { Title = title, CalibreSeries = series };
        builder.Authors.Clear();
        builder.Authors.Add(new EpubAuthor(author, author));
        builder.WriteTo(books.Combine("library", $"{title}.epub"));
    }

    private static async Task<Dictionary<string, List<string>>> RecommendationsAsync(HttpClient reader)
    {
        using var body = await JsonAsync(await reader.GetAsync(Path("/api/library/recommendations"), Token));
        return body.RootElement.EnumerateArray().ToDictionary(
            r => r.GetProperty("card").GetProperty("title").GetString()!,
            r => r.GetProperty("reasons").EnumerateArray().Select(Reason).ToList());
    }

    private static string Reason(JsonElement reason)
    {
        var kind = reason.GetProperty("kind").GetString()!;
        return reason.GetProperty("name").GetString() is { } name ? $"{kind}:{name}" : kind;
    }

    private static async Task ProgressAsync(HttpClient reader, int id, double progression)
    {
        var document = JsonSerializer.Serialize(new { modified = DateTimeOffset.UtcNow.ToString("O"), device = new { id = "urn:opdsy:web:test", name = "Web" }, progression });
        using var content = new StringContent(document, Encoding.UTF8, "application/json");
        using var saved = await reader.PutAsync(Path($"/api/library/publications/{id}/progression"), content, Token);
        Assert.True(saved.IsSuccessStatusCode);
    }

    [Fact]
    public async Task The_library_api_requires_a_session_cookie()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await PrepareAsync(admin);

        using var basic = await admin.GetAsync(Path("/api/library/home"), Token);
        Assert.Equal(HttpStatusCode.Unauthorized, basic.StatusCode);
        using var anonymous = factory.CreateClient();
        using var none = await anonymous.GetAsync(Path("/api/library/home"), Token);
        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
    }

    [Fact]
    public async Task Progression_saved_on_the_web_is_shared_with_opds()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var ids = await PrepareAsync(admin);
        using var reader = await SignInAsync(factory, Reader, ReaderPassword);
        var dune = ids["Dune"];

        using var empty = await reader.GetAsync(Path($"/api/library/publications/{dune}/progression"), Token);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.Empty(await empty.Content.ReadAsByteArrayAsync(Token));

        var document = JsonSerializer.Serialize(new
        {
            modified = DateTimeOffset.UtcNow.AddMinutes(-1).ToString("O"),
            device = new { id = "urn:opdsy:web:test", name = "Web" },
            progression = 0.4,
            locator = new { href = "OEBPS/chapter1.xhtml", progression = 0.4 },
        });
        using var content = new StringContent(document, Encoding.UTF8, "application/opds-progression+json");
        using var saved = await reader.PutAsync(Path($"/api/library/publications/{dune}/progression"), content, Token);
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);

        using var web = await JsonAsync(await reader.GetAsync(Path($"/api/library/publications/{dune}/progression"), Token));
        Assert.Equal(0.4, web.RootElement.GetProperty("progression").GetDouble());
        Assert.Equal("OEBPS/chapter1.xhtml", web.RootElement.GetProperty("locator").GetProperty("href").GetString());

        using var opdsClient = factory.CreateClient(Reader, ReaderPassword);
        using var opds = await JsonAsync(await opdsClient.GetAsync(Path($"/opds/v2/publications/{dune}/progression"), Token));
        Assert.Equal(0.4, opds.RootElement.GetProperty("progression").GetDouble());

        using var reading = await JsonAsync(await reader.GetAsync(Path("/api/library/publications?status=reading"), Token));
        var card = Assert.Single(reading.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(0.4, card.GetProperty("progress").GetProperty("progression").GetDouble());

        var finished = JsonSerializer.Serialize(new
        {
            modified = DateTimeOffset.UtcNow.ToString("O"),
            device = new { id = "urn:opdsy:web:test", name = "Web" },
            progression = 1,
        });
        using var finishedContent = new StringContent(finished, Encoding.UTF8, "application/json");
        using var markedRead = await reader.PutAsync(Path($"/api/library/publications/{dune}/progression"), finishedContent, Token);
        Assert.Equal(HttpStatusCode.OK, markedRead.StatusCode);
        using var read = await JsonAsync(await reader.GetAsync(Path("/api/library/publications?status=read"), Token));
        Assert.True(Assert.Single(read.RootElement.GetProperty("items").EnumerateArray()).GetProperty("progress").GetProperty("finished").GetBoolean());

        using var markedUnread = await reader.DeleteAsync(Path($"/api/library/publications/{dune}/progression"), Token);
        Assert.Equal(HttpStatusCode.NoContent, markedUnread.StatusCode);
        using var cleared = await reader.GetAsync(Path($"/api/library/publications/{dune}/progression"), Token);
        Assert.Empty(await cleared.Content.ReadAsByteArrayAsync(Token));
        using var unread = await JsonAsync(await reader.GetAsync(Path("/api/library/publications?status=unread"), Token));
        Assert.Contains(unread.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetInt32() == dune);
        using var stillReading = await JsonAsync(await reader.GetAsync(Path("/api/library/publications?status=reading"), Token));
        Assert.Empty(stillReading.RootElement.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Favourites_toggled_on_the_web_are_shared_with_opds()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var ids = await PrepareAsync(admin);
        using var reader = await SignInAsync(factory, Reader, ReaderPassword);
        var dune = ids["Dune"];

        using var before = await JsonAsync(await reader.GetAsync(Path($"/api/library/publications/{dune}"), Token));
        Assert.False(before.RootElement.GetProperty("favourite").GetBoolean());

        using var added = await reader.PutAsync(Path($"/api/library/publications/{dune}/favourite"), null, Token);
        Assert.Equal(HttpStatusCode.NoContent, added.StatusCode);
        using var secret = await reader.PutAsync(Path($"/api/library/publications/{ids["Secret"]}/favourite"), null, Token);
        Assert.Equal(HttpStatusCode.Forbidden, secret.StatusCode);

        using var detail = await JsonAsync(await reader.GetAsync(Path($"/api/library/publications/{dune}"), Token));
        Assert.True(detail.RootElement.GetProperty("favourite").GetBoolean());
        using var home = await JsonAsync(await reader.GetAsync(Path("/api/library/home"), Token));
        var shelf = home.RootElement.GetProperty("shelves").EnumerateArray().Single(s => s.GetProperty("key").GetString() == "favourites");
        Assert.Equal(["Dune"], shelf.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()));
        using var filtered = await JsonAsync(await reader.GetAsync(Path("/api/library/publications?favourite=true"), Token));
        Assert.Equal(["Dune"], filtered.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()));
        Assert.True(filtered.RootElement.GetProperty("items")[0].GetProperty("favourite").GetBoolean());
        using var all = await JsonAsync(await reader.GetAsync(Path("/api/library/publications"), Token));
        Assert.Equal(["Dune"], all.RootElement.GetProperty("items").EnumerateArray().Where(i => i.GetProperty("favourite").GetBoolean()).Select(i => i.GetProperty("title").GetString()));

        using var opdsClient = factory.CreateClient(Reader, ReaderPassword);
        using var feed = await JsonAsync(await opdsClient.GetAsync(Path("/opds/v2/favourites"), Token));
        Assert.Equal(["Dune"], feed.RootElement.GetProperty("publications").EnumerateArray().Select(p => p.GetProperty("metadata").GetProperty("title").GetString()));
        using var adminFeed = await JsonAsync(await admin.GetAsync(Path("/opds/v2/favourites"), Token));
        Assert.False(adminFeed.RootElement.TryGetProperty("publications", out var adminItems) && adminItems.GetArrayLength() > 0);

        using var removed = await reader.DeleteAsync(Path($"/api/library/publications/{dune}/favourite"), Token);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var after = await JsonAsync(await reader.GetAsync(Path("/api/library/home"), Token));
        Assert.DoesNotContain(after.RootElement.GetProperty("shelves").EnumerateArray(), s => s.GetProperty("key").GetString() == "favourites");
        using var none = await JsonAsync(await reader.GetAsync(Path("/api/library/publications?favourite=true"), Token));
        Assert.Equal(0, none.RootElement.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Annotations_saved_on_the_web_are_shared_with_opds()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var ids = await PrepareAsync(admin);
        using var reader = await SignInAsync(factory, Reader, ReaderPassword);
        var dune = ids["Dune"];
        using var detail = await JsonAsync(await reader.GetAsync(Path($"/api/library/publications/{dune}"), Token));
        var scope = detail.RootElement.GetProperty("identifier").GetString();
        var id = Guid.NewGuid();
        var created = DateTimeOffset.UtcNow.AddMinutes(-1).ToString("O", CultureInfo.InvariantCulture);
        var body = $$$"""{"@context":"http://www.w3.org/ns/anno.jsonld","id":"urn:uuid:{{{id}}}","type":"Annotation","created":"{{{created}}}","target":{"scope":"{{{scope}}}","selector":[]},"body":{"type":"TextualBody","value":"Spice"}}""";

        using var content = new StringContent(body, Encoding.UTF8, "application/ld+json");
        using var saved = await reader.PutAsync(Path($"/api/library/annotations/{id}"), content, Token);
        using var opdsClient = factory.CreateClient(Reader, ReaderPassword);
        using var list = await JsonAsync(await opdsClient.GetAsync(Path("/opds/v2/annotations"), Token));
        using var removed = await reader.DeleteAsync(Path($"/api/library/annotations/{id}"), Token);
        using var empty = await JsonAsync(await opdsClient.GetAsync(Path($"/opds/v2/publications/{dune}/annotations"), Token));

        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        var item = Assert.Single(list.RootElement.GetProperty("first").GetProperty("items").EnumerateArray());
        Assert.Equal("Spice", item.GetProperty("body").GetProperty("value").GetString());
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Empty(empty.RootElement.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Replacing_a_cover_gives_the_web_library_a_new_cover_url()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var dune = (await PrepareAsync(admin))["Dune"];
        using var reader = await SignInAsync(factory, Reader, ReaderPassword);

        async Task<string> CoverAfterUploadAsync(int width)
        {
            using var png = new ByteArrayContent(TestImages.Png(width, 900));
            png.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            using var upload = await admin.PutAsync(Path($"/api/admin/publications/{dune}/cover"), png, Token);
            Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);
            using var detail = await JsonAsync(await reader.GetAsync(Path($"/api/library/publications/{dune}"), Token));
            var cover = detail.RootElement.GetProperty("card").GetProperty("cover").GetString()!;
            Assert.Equal(cover.Replace("/images/cover", "/images/thumbnail-512", StringComparison.Ordinal), detail.RootElement.GetProperty("preview").GetString());
            return cover;
        }

        var first = await CoverAfterUploadAsync(600);
        await Task.Delay(20, Token);
        var second = await CoverAfterUploadAsync(500);

        Assert.NotEqual(first, second);
        using var image = await reader.GetAsync(Path(second), Token);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
    }

    [Fact]
    public async Task Facet_values_can_be_searched_within_the_readers_access()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await PrepareAsync(admin);
        using var reader = await SignInAsync(factory, Reader, ReaderPassword);

        using var found = await JsonAsync(await reader.GetAsync(Path("/api/library/facets/author?term=WRIT"), Token));
        var author = Assert.Single(found.RootElement.EnumerateArray());
        Assert.Equal("Jane Writer", author.GetProperty("label").GetString());
        Assert.Equal(2, author.GetProperty("count").GetInt32());

        using var literal = await JsonAsync(await reader.GetAsync(Path("/api/library/facets/author?term=%25"), Token));
        Assert.Empty(literal.RootElement.EnumerateArray());
        using var unknown = await reader.GetAsync(Path("/api/library/facets/publisher?term=a"), Token);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Facet_values_can_be_paged_without_a_term_in_a_stable_order()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books);
        var atlas = new EpubBuilder { Title = "Atlas" };
        atlas.Authors.Clear();
        atlas.Authors.AddRange([new("Zed Author", "Author, Zed"), new("Ann Other", "Other, Ann")]);
        atlas.WriteTo(books.Combine("library", "atlas.epub"));
        var bard = new EpubBuilder { Title = "Bard" };
        bard.Authors.Clear();
        bard.Authors.Add(new("Ann Other", "Other, Ann"));
        bard.WriteTo(books.Combine("library", "bard.epub"));
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await PrepareAsync(admin);
        await WaitForTitleAsync(admin, "Atlas");
        await WaitForTitleAsync(admin, "Bard");
        using var reader = await SignInAsync(factory, Reader, ReaderPassword);

        using var all = await JsonAsync(await reader.GetAsync(Path("/api/library/facets/author"), Token));
        Assert.Equal(["Ann Other", "Jane Writer", "Zed Author"], Labels(all));

        var paged = new List<string?>();
        for (var skip = 0; skip < 4; skip++)
        {
            using var page = await JsonAsync(await reader.GetAsync(Path($"/api/library/facets/author?skip={skip}&take=1"), Token));
            paged.AddRange(Labels(page));
        }

        Assert.Equal(["Ann Other", "Jane Writer", "Zed Author"], paged);
        using var searched = await JsonAsync(await reader.GetAsync(Path("/api/library/facets/author?term=er&skip=1&take=1"), Token));
        Assert.Equal(["Jane Writer"], Labels(searched));
        using var invalid = await reader.GetAsync(Path("/api/library/facets/author?take=0"), Token);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        static List<string?> Labels(JsonDocument document) => [.. document.RootElement.EnumerateArray().Select(a => a.GetProperty("label").GetString())];
    }

    [Fact]
    public async Task Epub_resources_are_sandboxed_and_cannot_escape_the_archive()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var ids = await PrepareAsync(admin);
        using var reader = await SignInAsync(factory, Reader, ReaderPassword);
        var root = $"/api/library/publications/{ids["Dune"]}/epub";

        using var structure = await JsonAsync(await reader.GetAsync(Path(root), Token));
        var href = structure.RootElement.GetProperty("spine")[0].GetProperty("href").GetString();
        Assert.Equal("OEBPS/chapter1.xhtml", href);
        Assert.True(structure.RootElement.GetProperty("spine")[0].GetProperty("size").GetInt64() > 0);
        Assert.Equal("Chapter 1", structure.RootElement.GetProperty("toc")[0].GetProperty("label").GetString());

        using var chapter = await reader.GetAsync(Path($"{root}/{href}"), Token);
        Assert.Equal(HttpStatusCode.OK, chapter.StatusCode);
        Assert.Equal("application/xhtml+xml", chapter.Content.Headers.ContentType!.MediaType);
        var policy = string.Join(";", chapter.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'none'", policy, StringComparison.Ordinal);
        Assert.Contains("sandbox allow-same-origin allow-scripts", policy, StringComparison.Ordinal);
        Assert.Contains("script-src 'none'", policy, StringComparison.Ordinal);
        Assert.Equal("SAMEORIGIN", Assert.Single(chapter.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("nosniff", Assert.Single(chapter.Headers.GetValues("X-Content-Type-Options")));

        foreach (var hostile in new[] { "OEBPS/..%2F..%2Fsecret.txt", "OEBPS/%2E%2E/%2E%2E/etc/passwd", "META-INF/container.xml", "OEBPS/content.opf", "OEBPS%5Cchapter1.xhtml", "OEBPS/missing.xhtml" })
        {
            using var response = await reader.GetAsync(Path($"{root}/{hostile}"), Token);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    [Theory]
    [InlineData("witchery.mobi")]
    [InlineData("witchery.azw")]
    public async Task Mobi_books_are_readable_through_the_epub_reader(string fileName)
    {
        using var books = new TestDirectory("opdsy-web-");
        new MobiBuilder { FullName = "Witchery", Text = "<html><body><h1>Opening</h1><p><img recindex=\"1\"/></p></body></html>", Cover = TestImages.Jpeg(20, 30) }
            .WriteTo(books.Combine("library", fileName));
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await PrepareAsync(admin);
        var id = await WaitForTitleAsync(admin, "Witchery");
        using var reader = await SignInAsync(factory, Reader, ReaderPassword);
        var root = $"/api/library/publications/{id}/epub";

        using var detail = await JsonAsync(await reader.GetAsync(Path($"/api/library/publications/{id}"), Token));
        Assert.True(detail.RootElement.GetProperty("readers").GetProperty("epub").GetBoolean());
        using var structure = await JsonAsync(await reader.GetAsync(Path(root), Token));
        Assert.Equal("part0001.html", structure.RootElement.GetProperty("spine")[0].GetProperty("href").GetString());
        Assert.Equal("Opening", structure.RootElement.GetProperty("toc")[0].GetProperty("label").GetString());

        using var part = await reader.GetAsync(Path($"{root}/part0001.html"), Token);
        Assert.Equal(HttpStatusCode.OK, part.StatusCode);
        Assert.Equal("text/html", part.Content.Headers.ContentType!.MediaType);
        Assert.Contains("script-src 'none'", string.Join(";", part.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
        Assert.Contains("src=\"image00001\"", await part.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        using var image = await reader.GetAsync(Path($"{root}/image00001"), Token);
        Assert.Equal("image/jpeg", image.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Turning_the_web_library_off_hides_it_and_refuses_reader_sign_in()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await PrepareAsync(admin);
        using var readerBefore = await SignInAsync(factory, Reader, ReaderPassword);

        using (var off = await admin.PutAsJsonAsync(Path("/api/admin/settings"), new { webLibrary = false }, Token))
        {
            Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        }

        using var adminSession = await SignInAsync(factory, Admin, AdminPassword);
        using var api = await adminSession.GetAsync(Path("/api/library/home"), Token);
        Assert.Equal(HttpStatusCode.NotFound, api.StatusCode);
        using var ui = await adminSession.GetAsync(Path("/library/"), Token);
        Assert.Equal(HttpStatusCode.NotFound, ui.StatusCode);
        using var adminUsers = await adminSession.GetAsync(Path("/api/admin/users"), Token);
        Assert.Equal(HttpStatusCode.OK, adminUsers.StatusCode);
        using var existing = await readerBefore.GetAsync(Path("/api/session"), Token);
        using var existingBody = JsonDocument.Parse(await existing.Content.ReadAsStringAsync(Token));
        Assert.False(existingBody.RootElement.GetProperty("authenticated").GetBoolean());

        using var anonymous = factory.CreateClient();
        using var refused = await anonymous.PostAsJsonAsync(Path("/api/session"), new { userName = Reader, password = ReaderPassword }, Token);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        using var opds = factory.CreateClient(Reader, ReaderPassword);
        using var feed = await opds.GetAsync(Path("/opds/v2/"), Token);
        Assert.Equal(HttpStatusCode.OK, feed.StatusCode);

        using var settings = await JsonAsync(await admin.GetAsync(Path("/api/admin/settings"), Token));
        Assert.False(settings.RootElement.GetProperty("webLibrary").GetBoolean());
        Assert.True(settings.RootElement.GetProperty("webLibraryConfigured").GetBoolean());
    }

    [Fact]
    public async Task The_configuration_override_turns_the_web_library_off()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books, enabled: false);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await PrepareAsync(admin);

        using (var on = await admin.PutAsJsonAsync(Path("/api/admin/settings"), new { webLibrary = true }, Token))
        {
            Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        }

        using var adminSession = await SignInAsync(factory, Admin, AdminPassword);
        using var api = await adminSession.GetAsync(Path("/api/library/home"), Token);
        Assert.Equal(HttpStatusCode.NotFound, api.StatusCode);
        using var plain = factory.CreateDefaultClient(new Uri("https://localhost"));
        using var root = await plain.GetAsync(Path("/"), Token);
        Assert.Equal("/admin/", root.Headers.Location!.OriginalString);
        using var status = await JsonAsync(await adminSession.GetAsync(Path("/api/session"), Token));
        Assert.False(status.RootElement.GetProperty("webLibrary").GetBoolean());
    }

    [Fact]
    public async Task Folders_can_be_browsed_and_used_to_filter_a_library()
    {
        using var books = new TestDirectory("opdsy-web-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var ids = await PrepareAsync(admin);
        using var session = await SignInAsync(factory, Admin, AdminPassword);
        using var libraries = await JsonAsync(await session.GetAsync(Path("/api/library/libraries"), Token));
        var library = libraries.RootElement.EnumerateArray().Single(l => l.GetProperty("name").GetString() == "Books");
        var id = library.GetProperty("id").GetInt32();
        Assert.Equal("Filesystem", library.GetProperty("organisation").GetString());

        using var root = await WaitForFoldersAsync(session, id);
        var top = root.RootElement.GetProperty("folders").EnumerateArray().Single();
        Assert.Equal(("Sci-Fi", "Sci-Fi", 1), (top.GetProperty("name").GetString(), top.GetProperty("path").GetString(), top.GetProperty("count").GetInt32()));
        Assert.False(top.GetProperty("favourite").GetBoolean());
        using (var favourite = await session.PutAsync(Path($"/api/library/favourites/folders/{id}/Sci-Fi"), null, Token))
        {
            Assert.Equal(HttpStatusCode.NoContent, favourite.StatusCode);
        }

        using (var starred = await JsonAsync(await session.GetAsync(Path($"/api/library/libraries/{id}/folders"), Token)))
        {
            Assert.True(starred.RootElement.GetProperty("folders")[0].GetProperty("favourite").GetBoolean());
        }

        using var nested = await JsonAsync(await session.GetAsync(Path($"/api/library/libraries/{id}/folders?path=Sci-Fi"), Token));
        Assert.Equal(["Sci-Fi/Classics"], nested.RootElement.GetProperty("folders").EnumerateArray().Select(f => f.GetProperty("path").GetString()));

        using var filtered = await JsonAsync(await session.GetAsync(Path($"/api/library/publications?library={id}&folder=Sci-Fi"), Token));
        Assert.Equal(["Dune"], filtered.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()));

        async Task<string?[]> DirectAsync(string query)
        {
            using var body = await JsonAsync(await session.GetAsync(Path($"/api/library/publications?library={id}&direct=true{query}"), Token));
            return [.. body.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString())];
        }

        Assert.Equal(["Emma"], await DirectAsync(""));
        Assert.Empty(await DirectAsync("&folder=Sci-Fi"));
        Assert.Equal(["Dune"], await DirectAsync("&folder=Sci-Fi/Classics"));
        using var directOrphan = await session.GetAsync(Path("/api/library/publications?direct=true"), Token);
        Assert.Equal(HttpStatusCode.BadRequest, directOrphan.StatusCode);

        Assert.Equal(JsonValueKind.Null, top.GetProperty("cover").ValueKind);
        using (var png = new ByteArrayContent(TestImages.Png(600, 900)))
        {
            png.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            using var upload = await admin.PutAsync(Path($"/api/admin/publications/{ids["Dune"]}/cover"), png, Token);
            Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);
        }

        using var covered = await JsonAsync(await session.GetAsync(Path($"/api/library/libraries/{id}/folders"), Token));
        var cover = covered.RootElement.GetProperty("folders").EnumerateArray().Single().GetProperty("cover").GetString();
        Assert.StartsWith($"/api/library/publications/{ids["Dune"]}/images/", cover, StringComparison.Ordinal);
        using (var home = await JsonAsync(await session.GetAsync(Path("/api/library/home"), Token)))
        {
            var starred = home.RootElement.GetProperty("folders").EnumerateArray().Single(f => f.GetProperty("path").GetString() == "Sci-Fi");
            Assert.Equal(cover, starred.GetProperty("cover").GetString());
            Assert.False(starred.GetProperty("read").GetBoolean());
        }

        Assert.False(top.GetProperty("read").GetBoolean());
        await ProgressAsync(session, ids["Dune"], 1);
        using (var finished = await JsonAsync(await session.GetAsync(Path($"/api/library/libraries/{id}/folders"), Token)))
        {
            Assert.True(finished.RootElement.GetProperty("folders")[0].GetProperty("read").GetBoolean());
        }

        using (var finishedNested = await JsonAsync(await session.GetAsync(Path($"/api/library/libraries/{id}/folders?path=Sci-Fi"), Token)))
        {
            Assert.True(finishedNested.RootElement.GetProperty("folders")[0].GetProperty("read").GetBoolean());
        }

        using (var home = await JsonAsync(await session.GetAsync(Path("/api/library/home"), Token)))
        {
            Assert.True(home.RootElement.GetProperty("folders").EnumerateArray().Single(f => f.GetProperty("path").GetString() == "Sci-Fi").GetProperty("read").GetBoolean());
        }

        using var unknown = await session.GetAsync(Path($"/api/library/libraries/{id}/folders?path=Nope"), Token);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        using var escape = await session.GetAsync(Path($"/api/library/publications?library={id}&folder=../x"), Token);
        Assert.Equal(HttpStatusCode.BadRequest, escape.StatusCode);
        using var orphan = await session.GetAsync(Path("/api/library/publications?folder=Sci-Fi"), Token);
        Assert.Equal(HttpStatusCode.BadRequest, orphan.StatusCode);

        var hidden = libraries.RootElement.EnumerateArray().Single(l => l.GetProperty("name").GetString() == "Private").GetProperty("id").GetInt32();
        using var reader = await SignInAsync(factory, Reader, ReaderPassword);
        using var denied = await reader.GetAsync(Path($"/api/library/libraries/{hidden}/folders"), Token);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task Folder_search_matches_folder_names_at_any_depth_not_authors()
    {
        using var books = new TestDirectory("opdsy-web-");
        foreach (var (folder, title) in new[] { ("Comics/DC/Batman", "Year One"), ("Comics/DC/Batman/Annuals", "Annual"), ("Novels/Batman Begins", "Begins"), ("Novels/Crime/Écrits", "Notes") })
        {
            var directory = books.Combine(["library", .. folder.Split('/')]);
            Directory.CreateDirectory(directory);
            var epub = new EpubBuilder { Title = title };
            epub.Authors[0] = new EpubAuthor("Frank Miller");
            epub.WriteTo(System.IO.Path.Combine(directory, $"{title}.epub"));
        }

        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForTitleAsync(admin, "Notes");
        using var session = await SignInAsync(factory, Admin, AdminPassword);
        using var libraries = await JsonAsync(await session.GetAsync(Path("/api/library/libraries"), Token));
        var id = libraries.RootElement.EnumerateArray().Single(l => l.GetProperty("name").GetString() == "Books").GetProperty("id").GetInt32();

        async Task<(string?, string?, int)[]> SearchAsync(string query)
        {
            using var body = await JsonAsync(await session.GetAsync(Path($"/api/library/libraries/{id}/folders?{query}"), Token));
            return [.. body.RootElement.GetProperty("folders").EnumerateArray().Select(f => (f.GetProperty("name").GetString(), f.GetProperty("path").GetString(), f.GetProperty("count").GetInt32()))];
        }

        Assert.Equal([("Batman", "Comics/DC/Batman", 2), ("Batman Begins", "Novels/Batman Begins", 1)], await SearchAsync("q=batman"));
        Assert.Equal([("Batman Begins", "Novels/Batman Begins", 1)], await SearchAsync("q=batman&path=Novels"));
        Assert.Equal([("Batman Begins", "Novels/Batman Begins", 1)], await SearchAsync("q=begins%20BAT"));
        Assert.Equal([("Écrits", "Novels/Crime/Écrits", 1)], await SearchAsync("q=ecrits"));
        Assert.Empty(await SearchAsync("q=miller"));
        Assert.Empty(await SearchAsync("q=%21%21"));
        Assert.Equal(["Comics", "Novels", "Sci-Fi"], (await SearchAsync("q=%20")).Select(f => f.Item1));

        using var unknown = await session.GetAsync(Path($"/api/library/libraries/{id}/folders?path=Nope&q=batman"), Token);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        using var tooLong = await session.GetAsync(Path($"/api/library/libraries/{id}/folders?q={new string('a', 257)}"), Token);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }

    [Fact]
    public async Task Series_pages_and_lists_accept_up_to_two_hundred_items()
    {
        using var books = new TestDirectory("opdsy-web-");
        Directory.CreateDirectory(books.Combine("library", "Saga"));
        foreach (var (title, index) in new[] { ("Saga One", "1"), ("Saga Two", "2"), ("Saga Three", "3") })
        {
            new EpubBuilder { Title = title, CalibreSeries = ("Saga", index) }.WriteTo(books.Combine("library", "Saga", $"{title}.epub"));
        }

        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var id = await WaitForTitleAsync(admin, "Saga Three");
        using var session = await SignInAsync(factory, Admin, AdminPassword);
        using var detail = await JsonAsync(await session.GetAsync(Path($"/api/library/publications/{id}"), Token));
        var series = detail.RootElement.GetProperty("card").GetProperty("series").GetProperty("id").GetInt32();

        async Task<(int Total, string?[] Titles)> SeriesAsync(string query)
        {
            using var body = await JsonAsync(await session.GetAsync(Path($"/api/library/series/{series}{query}"), Token));
            return (body.RootElement.GetProperty("total").GetInt32(), [.. body.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString())]);
        }

        var all = await SeriesAsync("");
        Assert.Equal(3, all.Total);
        Assert.Equal(["Saga One", "Saga Two", "Saga Three"], all.Titles);
        var page = await SeriesAsync("?skip=1&take=1");
        Assert.Equal(3, page.Total);
        Assert.Equal(["Saga Two"], page.Titles);

        using var largest = await session.GetAsync(Path("/api/library/publications?take=200"), Token);
        Assert.Equal(HttpStatusCode.OK, largest.StatusCode);
        foreach (var path in new[] { "/api/library/publications?take=201", $"/api/library/series/{series}?take=201", $"/api/library/series/{series}?skip=-1" })
        {
            using var rejected = await session.GetAsync(Path(path), Token);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
    }

    private static async Task<JsonDocument> WaitForFoldersAsync(HttpClient client, int libraryId)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var body = await JsonAsync(await client.GetAsync(Path($"/api/library/libraries/{libraryId}/folders"), Token));
            if (body.RootElement.GetProperty("folders").GetArrayLength() > 0)
            {
                return body;
            }

            body.Dispose();
            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The folders were not indexed in time.");
    }

    [Fact]
    public async Task Sessions_download_zipped_audiobooks_from_libraries_they_can_access()
    {
        using var books = new TestDirectory("opdsy-web-");
        foreach (var (folder, album) in new[] { ("library", "Long Listen"), ("private", "Hidden Listen") })
        {
            for (var track = 1; track <= 2; track++)
            {
                new AudioBuilder { Title = $"Part {track}", Album = album, Artist = "Lou Author", TrackNumber = track, LowBitrate = true, Frames = 200 }
                    .WriteTo(books.Combine(folder, album, $"0{track}.mp3"));
            }
        }

        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var ids = await PrepareAsync(admin);
        var listen = await WaitForTitleAsync(admin, "Long Listen");
        var hidden = await WaitForTitleAsync(admin, "Hidden Listen");
        using var reader = await SignInAsync(factory, Reader, ReaderPassword);

        using (var detail = await JsonAsync(await reader.GetAsync(Path($"/api/library/publications/{listen}"), Token)))
        {
            Assert.True(detail.RootElement.GetProperty("audiobookPackage").GetBoolean());
        }

        using (var epub = await JsonAsync(await reader.GetAsync(Path($"/api/library/publications/{ids["Dune"]}"), Token)))
        {
            Assert.False(epub.RootElement.GetProperty("audiobookPackage").GetBoolean());
        }

        using (var package = await reader.GetAsync(Path($"/api/library/publications/{listen}/audiobook/package"), Token))
        {
            Assert.Equal(HttpStatusCode.OK, package.StatusCode);
            Assert.Equal("application/audiobook+zip", package.Content.Headers.ContentType?.MediaType);
            await using var zip = new ZipArchive(await package.Content.ReadAsStreamAsync(Token), ZipArchiveMode.Read);
            Assert.Equal(3, zip.Entries.Count);
        }

        using var denied = await reader.GetAsync(Path($"/api/library/publications/{hidden}/audiobook/package"), Token);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var notAudio = await reader.GetAsync(Path($"/api/library/publications/{ids["Dune"]}/audiobook/package"), Token);
        Assert.Equal(HttpStatusCode.NotFound, notAudio.StatusCode);
        using var anonymous = factory.CreateClient();
        using var signedOut = await anonymous.GetAsync(Path($"/api/library/publications/{listen}/audiobook/package"), Token);
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);
    }

    private static Uri Path(string path) => new(path, UriKind.Relative);

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Token)}");
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        }
    }

    private static async Task<HttpClient> SignInAsync(OpdsyServerFactory factory, string userName, string password)
    {
        var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(Path("/api/session"), new { userName, password }, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    private static OpdsyServerFactory CreateServer(TestDirectory books, bool enabled = true)
    {
        Directory.CreateDirectory(books.Combine("library", "Sci-Fi", "Classics"));
        Directory.CreateDirectory(books.Combine("private"));
        new EpubBuilder { Title = "Dune" }.WriteTo(books.Combine("library", "Sci-Fi", "Classics", "dune.epub"));
        new EpubBuilder { Title = "Emma" }.WriteTo(books.Combine("library", "emma.epub"));
        new EpubBuilder { Title = "Secret" }.WriteTo(books.Combine("private", "secret.epub"));
        return new OpdsyServerFactory(new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Books",
            ["Opdsy:Libraries:0:Path"] = "library",
            ["Opdsy:Libraries:1:Name"] = "Private",
            ["Opdsy:Libraries:1:Path"] = "private",
            ["Opdsy:WebLibrary:Enabled"] = enabled ? "true" : "false",
        });
    }

    private static async Task<Dictionary<string, int>> PrepareAsync(HttpClient admin)
    {
        var ids = await WaitForPublicationsAsync(admin);
        using (var user = await admin.PostAsJsonAsync(Path("/api/admin/users"), new { userName = Reader, password = ReaderPassword, role = "reader" }, Token))
        {
            Assert.Equal(HttpStatusCode.Created, user.StatusCode);
        }

        using var libraries = await JsonAsync(await admin.GetAsync(Path("/api/admin/libraries"), Token));
        var restricted = libraries.RootElement.EnumerateArray().Single(l => l.GetProperty("name").GetString() == "Private").GetProperty("id").GetInt32();
        using var access = await admin.PutAsJsonAsync(Path($"/api/admin/libraries/{restricted}/access"), new { restricted = true, allowAnonymous = false, userIds = Array.Empty<int>() }, Token);
        Assert.Equal(HttpStatusCode.OK, access.StatusCode);
        return ids;
    }

    private static async Task<int> WaitForTitleAsync(HttpClient client, string title)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            if ((await WaitForPublicationsAsync(client)).TryGetValue(title, out var id))
            {
                return id;
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException($"{title} was not scanned.");
    }

    private static async Task<Dictionary<string, int>> WaitForPublicationsAsync(HttpClient client)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            using var response = await client.GetAsync(Path("/api/admin/publications"), Token);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
                var items = body.RootElement.GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("title").GetString()!, i => i.GetProperty("id").GetInt32());
                if (items.ContainsKey("Dune") && items.ContainsKey("Emma") && items.ContainsKey("Secret"))
                {
                    return items;
                }
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The library was not scanned in time.");
    }
}
