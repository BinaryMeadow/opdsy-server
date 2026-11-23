using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Opdsy.Server.Admin.Duplicates;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class DuplicateEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Exact_and_likely_duplicates_are_listed_and_only_managed_copies_can_be_deleted()
    {
        using var books = new TestDirectory("opdsy-duplicates-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (exact, likely) = await WaitForDuplicatesAsync(admin);

        var files = exact.GetProperty("files").EnumerateArray().ToList();
        Assert.Equal(["Dune copy.epub", "dune.epub", "dune.epub"], files.Select(f => f.GetProperty("relativePath").GetString()));
        Assert.Equal([true, true, false], files.Select(f => f.GetProperty("canDelete").GetBoolean()));
        Assert.Equal(files.Sum(f => f.GetProperty("length").GetInt64()), exact.GetProperty("totalBytes").GetInt64());
        Assert.Equal("emma|jane austen", likely.GetProperty("key").GetString());
        Assert.Equal(["emma 2.epub", "emma.epub"], likely.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("relativePath").GetString()));

        using var readOnly = await admin.DeleteAsync(Path($"/api/admin/duplicates/files/{files[2].GetProperty("id").GetInt32()}"), Token);
        using var deleted = await admin.DeleteAsync(Path($"/api/admin/duplicates/files/{files[0].GetProperty("id").GetInt32()}"), Token);
        var afterDelete = await admin.GetStringAsync(Path("/api/admin/duplicates?kind=exact"), Token);
        Assert.DoesNotContain("Dune copy.epub", afterDelete, StringComparison.Ordinal);
        using var missing = await admin.DeleteAsync(Path("/api/admin/duplicates/files/9999"), Token);
        using var bogus = await admin.GetAsync(Path("/api/admin/duplicates?kind=similar"), Token);

        Assert.Equal(HttpStatusCode.Conflict, readOnly.StatusCode);
        Assert.Contains(DuplicateService.ReadOnlyLibrary, await readOnly.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.False(File.Exists(books.Combine("managed", "Dune copy.epub")));
        Assert.True(File.Exists(books.Combine("shelf", "dune.epub")));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, bogus.StatusCode);
        Assert.Contains("duplicate.deleted", await admin.GetStringAsync(Path("/api/admin/audit"), Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_last_remaining_copy_is_never_deleted()
    {
        using var books = new TestDirectory("opdsy-duplicates-");
        await using var factory = CreateServer(books, withShelf: false);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (exact, _) = await WaitForDuplicatesAsync(admin, expectedCopies: 2);
        var ids = exact.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("id").GetInt32()).ToList();
        File.Delete(books.Combine("managed", "dune.epub"));

        using var refused = await admin.DeleteAsync(Path($"/api/admin/duplicates/files/{ids[0]}"), Token);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains(DuplicateService.NotADuplicate, await refused.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.True(File.Exists(books.Combine("managed", "Dune copy.epub")));
    }

    [Fact]
    public async Task Duplicate_endpoints_require_an_administrator()
    {
        using var books = new TestDirectory("opdsy-duplicates-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var (exact, _) = await WaitForDuplicatesAsync(admin);
        using (var user = await admin.PostAsJsonAsync(Path("/api/admin/users"), new { userName = "reader", password = "reader password 1", role = "reader" }, Token))
        {
            Assert.Equal(HttpStatusCode.Created, user.StatusCode);
        }

        using var reader = factory.CreateClient("reader", "reader password 1");
        using var list = await reader.GetAsync(Path("/api/admin/duplicates"), Token);
        using var delete = await reader.DeleteAsync(Path($"/api/admin/duplicates/files/{exact.GetProperty("files")[0].GetProperty("id").GetInt32()}"), Token);

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.True(File.Exists(books.Combine("managed", "Dune copy.epub")));
    }

    [Fact]
    public async Task Libraries_can_leave_numbered_series_files_out_of_likely_duplicates()
    {
        using var books = new TestDirectory("opdsy-duplicates-");
        foreach (var series in new[] { "Amulet", "Bone" })
        {
            Directory.CreateDirectory(books.Combine("comics", series));
            Book("1", "Unknown").WriteTo(books.Combine("comics", series, "1.epub"));
        }

        Book("2", "Unknown").WriteTo(books.Combine("comics", "Amulet", "2.epub"));
        File.Copy(books.Combine("comics", "Amulet", "2.epub"), books.Combine("comics", "Bone", "2.epub"));
        Book("Emma", "Jane Austen").WriteTo(books.Combine("comics", "emma.epub"));
        Book("EMMA!", "jane  austen").WriteTo(books.Combine("comics", "emma 2.epub"));
        await using var factory = new OpdsyServerFactory(new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Comics",
            ["Opdsy:Libraries:0:Path"] = "comics",
            ["Opdsy:Libraries:0:SkipSubfolderMatching"] = "true",
        });
        using var admin = factory.CreateClient(Admin, AdminPassword);

        var (exact, likely) = await WaitForDuplicatesAsync(admin, expectedCopies: 2);

        Assert.Equal(["Amulet/2.epub", "Bone/2.epub"], exact.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("relativePath").GetString()));
        Assert.Equal("emma|jane austen", likely.GetProperty("key").GetString());
    }

    [Theory]
    [InlineData("  Émma:  A Novel! ", "emma a novel")]
    [InlineData("L'Étranger", "l etranger")]
    [InlineData(null, "")]
    public void Titles_and_authors_are_normalised_for_matching(string? value, string expected) =>
        Assert.Equal(expected, DuplicateService.Normalise(value));

    private static Uri Path(string path) => new(path, UriKind.Relative);

    private static OpdsyServerFactory CreateServer(TestDirectory books, bool withShelf = true)
    {
        Directory.CreateDirectory(books.Combine("managed"));
        new EpubBuilder { Title = "Dune" }.WriteTo(books.Combine("managed", "dune.epub"));
        File.Copy(books.Combine("managed", "dune.epub"), books.Combine("managed", "Dune copy.epub"));
        Book("Emma", "Jane Austen").WriteTo(books.Combine("managed", "emma.epub"));
        Book("EMMA!", "jane  austen").WriteTo(books.Combine("managed", "emma 2.epub"));
        new EpubBuilder { Title = "Solo" }.WriteTo(books.Combine("managed", "solo.epub"));
        var settings = new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Managed",
            ["Opdsy:Libraries:0:Path"] = "managed",
            ["Opdsy:Libraries:0:Mode"] = "Managed",
            ["Opdsy:Libraries:0:Template"] = "{author}/{title}",
        };
        if (withShelf)
        {
            Directory.CreateDirectory(books.Combine("shelf"));
            File.Copy(books.Combine("managed", "dune.epub"), books.Combine("shelf", "dune.epub"));
            settings["Opdsy:Libraries:1:Name"] = "Shelf";
            settings["Opdsy:Libraries:1:Path"] = "shelf";
        }

        return new OpdsyServerFactory(settings);
    }

    private static EpubBuilder Book(string title, string author)
    {
        var builder = new EpubBuilder { Title = title };
        builder.Authors.Clear();
        builder.Authors.Add(new EpubAuthor(author));
        return builder;
    }

    private static async Task<(JsonElement Exact, JsonElement Likely)> WaitForDuplicatesAsync(HttpClient client, int expectedCopies = 3)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            using var exact = JsonDocument.Parse(await client.GetStringAsync(Path("/api/admin/duplicates?kind=exact"), Token));
            using var likely = JsonDocument.Parse(await client.GetStringAsync(Path("/api/admin/duplicates?kind=likely"), Token));
            var exactGroups = exact.RootElement.GetProperty("items");
            var likelyGroups = likely.RootElement.GetProperty("items");
            if (exactGroups.GetArrayLength() == 1 && exactGroups[0].GetProperty("files").GetArrayLength() == expectedCopies && likelyGroups.GetArrayLength() == 1)
            {
                return (exactGroups[0].Clone(), likelyGroups[0].Clone());
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The libraries were not scanned in time.");
    }
}
