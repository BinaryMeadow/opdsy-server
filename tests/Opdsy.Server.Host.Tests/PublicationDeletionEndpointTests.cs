using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Opdsy.Server.Admin.Publications;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class PublicationDeletionEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_managed_publication_is_deleted_from_disk_and_the_catalogue()
    {
        using var books = new TestDirectory("opdsy-delete-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var solo = await WaitForPublicationAsync(admin, "Solo");
        using (var detail = JsonDocument.Parse(await admin.GetStringAsync(Path($"/api/admin/publications/{solo}"), Token)))
        {
            Assert.True(detail.RootElement.GetProperty("canDelete").GetBoolean());
        }

        using var deleted = await admin.DeleteAsync(Path($"/api/admin/publications/{solo}"), Token);
        using var gone = await admin.GetAsync(Path($"/api/admin/publications/{solo}"), Token);
        using var again = await admin.DeleteAsync(Path($"/api/admin/publications/{solo}"), Token);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.False(Directory.Exists(books.Combine("managed", "Ann Author")));
        Assert.True(File.Exists(books.Combine("managed", "dune.epub")));
        Assert.Contains("publication.deleted", await admin.GetStringAsync(Path("/api/admin/audit"), Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_publication_outside_a_managed_library_is_not_deleted()
    {
        using var books = new TestDirectory("opdsy-delete-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var atlas = await WaitForPublicationAsync(admin, "Atlas");
        using (var detail = JsonDocument.Parse(await admin.GetStringAsync(Path($"/api/admin/publications/{atlas}"), Token)))
        {
            Assert.False(detail.RootElement.GetProperty("canDelete").GetBoolean());
        }

        using var refused = await admin.DeleteAsync(Path($"/api/admin/publications/{atlas}"), Token);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains(PublicationDeletionService.ReadOnlyLibrary, await refused.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.True(File.Exists(books.Combine("shelf", "atlas.epub")));
    }

    [Fact]
    public async Task Deleting_a_publication_requires_an_administrator()
    {
        using var books = new TestDirectory("opdsy-delete-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var solo = await WaitForPublicationAsync(admin, "Solo");
        using (var user = await admin.PostAsJsonAsync(Path("/api/admin/users"), new { userName = "reader", password = "reader password 1", role = "reader" }, Token))
        {
            Assert.Equal(HttpStatusCode.Created, user.StatusCode);
        }

        using var reader = factory.CreateClient("reader", "reader password 1");
        using var refused = await reader.DeleteAsync(Path($"/api/admin/publications/{solo}"), Token);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.True(File.Exists(books.Combine("managed", "Ann Author", "Solo", "solo.epub")));
    }

    private static Uri Path(string path) => new(path, UriKind.Relative);

    private static OpdsyServerFactory CreateServer(TestDirectory books)
    {
        Directory.CreateDirectory(books.Combine("managed", "Ann Author", "Solo", "@eaDir"));
        new EpubBuilder { Title = "Dune" }.WriteTo(books.Combine("managed", "dune.epub"));
        new EpubBuilder { Title = "Solo" }.WriteTo(books.Combine("managed", "Ann Author", "Solo", "solo.epub"));
        File.WriteAllText(books.Combine("managed", "Ann Author", "Solo", "@eaDir", "solo.epub@SynoEAStream"), "x");
        File.WriteAllText(books.Combine("managed", "Ann Author", ".DS_Store"), "x");
        Directory.CreateDirectory(books.Combine("shelf"));
        new EpubBuilder { Title = "Atlas" }.WriteTo(books.Combine("shelf", "atlas.epub"));
        return new OpdsyServerFactory(new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Managed",
            ["Opdsy:Libraries:0:Path"] = "managed",
            ["Opdsy:Libraries:0:Mode"] = "Managed",
            ["Opdsy:Libraries:0:Template"] = "{author}/{title}",
            ["Opdsy:Libraries:1:Name"] = "Shelf",
            ["Opdsy:Libraries:1:Path"] = "shelf",
        });
    }

    private static async Task<int> WaitForPublicationAsync(HttpClient client, string title)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            using var page = JsonDocument.Parse(await client.GetStringAsync(Path("/api/admin/publications?take=50"), Token));
            var match = page.RootElement.GetProperty("items").EnumerateArray().FirstOrDefault(i => i.GetProperty("title").GetString() == title);
            if (match.ValueKind == JsonValueKind.Object)
            {
                return match.GetProperty("id").GetInt32();
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The libraries were not scanned in time.");
    }
}
