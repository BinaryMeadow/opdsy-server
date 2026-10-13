using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class OrganisationEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Organisation_endpoints_require_an_administrator()
    {
        using var books = new TestDirectory("opdsy-organisation-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var id = await WaitForLibraryAsync(admin);
        using (var created = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName = "reader", password = "reader password 1", role = "reader" }, Token))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        using var anonymous = factory.CreateClient();
        using var reader = factory.CreateClient("reader", "reader password 1");

        foreach (var (method, path) in Routes(id))
        {
            using var anonymousRequest = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = JsonContent.Create(new { }) };
            using var readerRequest = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = JsonContent.Create(new { }) };
            using var anonymousResponse = await anonymous.SendAsync(anonymousRequest, Token);
            using var readerResponse = await reader.SendAsync(readerRequest, Token);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, readerResponse.StatusCode);
        }

        Assert.True(File.Exists(Path.Combine(books.Path, "incoming", "dune.epub")));
    }

    [Fact]
    public async Task Administrators_can_preview_confirm_and_undo_an_import()
    {
        using var books = new TestDirectory("opdsy-organisation-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var id = await WaitForLibraryAsync(admin);
        var imports = $"/api/admin/libraries/{id.ToString(CultureInfo.InvariantCulture)}/imports";

        using var preview = await admin.PostAsync(new Uri(imports, UriKind.Relative), null, Token);
        Assert.Equal(HttpStatusCode.Created, preview.StatusCode);
        using var previewBody = JsonDocument.Parse(await preview.Content.ReadAsStringAsync(Token));
        var batchId = previewBody.RootElement.GetProperty("batchId").GetString()!;
        var fingerprint = previewBody.RootElement.GetProperty("fingerprint").GetString()!;
        Assert.Equal(imports + "/" + batchId, preview.Headers.Location!.OriginalString);
        Assert.Equal("Previewed", previewBody.RootElement.GetProperty("state").GetString());
        Assert.Equal("Frank Herbert/Dune.epub", previewBody.RootElement.GetProperty("items")[0].GetProperty("target").GetString());

        using var list = await admin.GetAsync(new Uri(imports, UriKind.Relative), Token);
        using var listBody = JsonDocument.Parse(await list.Content.ReadAsStringAsync(Token));
        Assert.Equal(batchId, listBody.RootElement[0].GetProperty("batchId").GetString());

        using var wrong = await admin.PostAsJsonAsync(new Uri(imports + "/" + batchId + "/confirm", UriKind.Relative), new { fingerprint = "nope" }, Token);
        Assert.Equal(HttpStatusCode.Conflict, wrong.StatusCode);
        Assert.Equal("application/problem+json", wrong.Content.Headers.ContentType?.MediaType);

        using var confirm = await admin.PostAsJsonAsync(new Uri(imports + "/" + batchId + "/confirm", UriKind.Relative), new { fingerprint }, Token);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        Assert.True(File.Exists(Path.Combine(books.Path, "library", "Frank Herbert", "Dune.epub")));

        using var get = await admin.GetAsync(new Uri(imports + "/" + batchId, UriKind.Relative), Token);
        using var getBody = JsonDocument.Parse(await get.Content.ReadAsStringAsync(Token));
        Assert.Equal("Completed", getBody.RootElement.GetProperty("state").GetString());
        Assert.Equal("Moved", getBody.RootElement.GetProperty("items")[0].GetProperty("state").GetString());

        using var undo = await admin.PostAsync(new Uri(imports + "/" + batchId + "/undo", UriKind.Relative), null, Token);
        Assert.Equal(HttpStatusCode.OK, undo.StatusCode);
        Assert.True(File.Exists(Path.Combine(books.Path, "incoming", "dune.epub")));
        Assert.False(Directory.Exists(Path.Combine(books.Path, "library", "Frank Herbert")));

        using var missing = await admin.GetAsync(new Uri(imports + "/" + new string('a', 32), UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var unknown = await admin.PostAsync(new Uri("/api/admin/libraries/999/imports", UriKind.Relative), null, Token);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Organisation_preview_validates_and_reports_proposed_folders()
    {
        using var books = new TestDirectory("opdsy-organisation-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var id = await WaitForLibraryAsync(admin);
        var path = new Uri($"/api/admin/libraries/{id.ToString(CultureInfo.InvariantCulture)}/organisation/preview", UriKind.Relative);

        using var invalid = await admin.PostAsJsonAsync(path, new { mode = "Managed", template = "{author}/{nope}" }, Token);
        using var valid = await admin.PostAsJsonAsync(path, new { mode = "Hybrid", rules = new[] { new { field = "language", value = "en", groupBy = "{language}" } } }, Token);

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        using var body = JsonDocument.Parse(await valid.Content.ReadAsStringAsync(Token));
        Assert.Equal("Hybrid", body.RootElement.GetProperty("mode").GetString());
        Assert.Equal(1, body.RootElement.GetProperty("publications").GetInt32());
        Assert.Equal("en", body.RootElement.GetProperty("folders")[0].GetProperty("path").GetString());
    }

    private static IEnumerable<(HttpMethod Method, string Path)> Routes(int id)
    {
        var root = "/api/admin/libraries/" + id.ToString(CultureInfo.InvariantCulture);
        var batch = new string('a', 32);
        yield return (HttpMethod.Post, root + "/organisation/preview");
        yield return (HttpMethod.Post, root + "/imports");
        yield return (HttpMethod.Get, root + "/imports");
        yield return (HttpMethod.Get, root + "/imports/" + batch);
        yield return (HttpMethod.Post, root + "/imports/" + batch + "/confirm");
        yield return (HttpMethod.Post, root + "/imports/" + batch + "/undo");
    }

    private static OpdsyServerFactory CreateServer(TestDirectory books)
    {
        Directory.CreateDirectory(books.Combine("library"));
        Directory.CreateDirectory(books.Combine("incoming"));
        new EpubBuilder { Title = "Existing" }.WriteTo(books.Combine("library", "existing.epub"));
        var dune = new EpubBuilder { Title = "Dune" };
        dune.Authors.Clear();
        dune.Authors.Add(new EpubAuthor("Frank Herbert"));
        dune.WriteTo(books.Combine("incoming", "dune.epub"));
        return new OpdsyServerFactory(new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Managed",
            ["Opdsy:Libraries:0:Path"] = "library",
            ["Opdsy:Libraries:0:Mode"] = "Managed",
            ["Opdsy:Libraries:0:Template"] = "{author}/{title}",
            ["Opdsy:Libraries:0:Incoming"] = "incoming",
        });
    }

    private static async Task<int> WaitForLibraryAsync(HttpClient client)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            using var response = await client.GetAsync(new Uri("/opds/v2/folders", UriKind.Relative), Token);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                using var feed = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
                var navigation = feed.RootElement.GetProperty("navigation");
                if (navigation.GetArrayLength() == 1 && navigation[0].GetProperty("properties").GetProperty("numberOfItems").GetInt32() == 1)
                {
                    var href = navigation[0].GetProperty("href").GetString()!;
                    var segments = href.Split('/');
                    return int.Parse(segments[Array.IndexOf(segments, "libraries") + 1], CultureInfo.InvariantCulture);
                }
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The library was not scanned in time.");
    }
}
