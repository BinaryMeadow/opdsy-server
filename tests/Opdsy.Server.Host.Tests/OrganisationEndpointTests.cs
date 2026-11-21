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
        yield return (HttpMethod.Post, root + "/organisation/preview");
    }

    private static OpdsyServerFactory CreateServer(TestDirectory books)
    {
        Directory.CreateDirectory(books.Combine("library"));
        new EpubBuilder { Title = "Existing" }.WriteTo(books.Combine("library", "existing.epub"));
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
