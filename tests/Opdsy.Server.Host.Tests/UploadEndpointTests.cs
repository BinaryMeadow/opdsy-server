using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class UploadEndpointTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Uploaded_books_are_imported_into_a_managed_library_and_scanned()
    {
        using var books = new TestDirectory("opdsy-uploads-");
        await using var factory = CreateServer(books, managed: true);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var library = await LibraryIdAsync(admin);

        using var content = Upload(
            (Epub(books, "Dune", "Frank Herbert"), "../../evil/Dune.EPUB"),
            (Epub(books, "Emma", "Jane Austen"), "emma.epub"),
            ("not really a book"u8.ToArray(), "fake.epub"),
            ("plain"u8.ToArray(), "script.sh"));
        using var response = await admin.PostAsync(Path($"/api/admin/libraries/{library}/uploads"), content, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        var files = body.RootElement.GetProperty("files").EnumerateArray().ToList();

        Assert.Equal(2, body.RootElement.GetProperty("imported").GetInt32());
        Assert.Equal(2, body.RootElement.GetProperty("rejected").GetInt32());
        Assert.Equal("Imported", files[0].GetProperty("state").GetString());
        Assert.Equal("Frank Herbert/Dune.epub", files[0].GetProperty("target").GetString());
        Assert.Equal("Rejected", files[2].GetProperty("state").GetString());
        Assert.Contains("EPUB", files[2].GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.Equal("The file type is not supported.", files[3].GetProperty("error").GetString());
        Assert.True(System.IO.File.Exists(books.Combine("library", "Frank Herbert", "Dune.epub")));
        Assert.False(Directory.Exists(books.Combine("evil")));
        Assert.False(Directory.Exists(books.Combine("library", ".opdsy-uploads")));

        await WaitForTitleAsync(admin, "Emma");
        var audit = await admin.GetStringAsync(Path("/api/admin/audit"), Token);
        Assert.Contains("upload.accepted", audit, StringComparison.Ordinal);
        Assert.Contains("upload.rejected", audit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uploads_to_a_filesystem_library_are_filed_by_author_and_title()
    {
        using var books = new TestDirectory("opdsy-uploads-");
        await using var factory = CreateServer(books, managed: false);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var library = await LibraryIdAsync(admin);

        using var content = Upload((Epub(books, "Dune", "Frank Herbert"), "dune.epub"));
        using var response = await admin.PostAsync(Path($"/api/admin/libraries/{library}/uploads"), content, Token);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        using var nothing = Upload();
        using var missing = await admin.PostAsync(Path("/api/admin/libraries/9999/uploads"), nothing, Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Frank Herbert/Dune.epub", body.RootElement.GetProperty("files")[0].GetProperty("target").GetString());
        Assert.True(System.IO.File.Exists(books.Combine("library", "Frank Herbert", "Dune.epub")));
        Assert.False(Directory.Exists(books.Combine("library", ".opdsy-uploads")));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        await WaitForTitleAsync(admin, "Dune");
    }

    [Fact]
    public async Task Uploads_are_refused_when_the_library_type_or_size_does_not_fit()
    {
        using (var audio = new TestDirectory("opdsy-uploads-"))
        await using (var factory = CreateServer(audio, managed: false, ("Opdsy:Libraries:0:Kind", "Audiobooks")))
        {
            using var admin = factory.CreateClient(Admin, AdminPassword);
            var library = await LibraryIdAsync(admin);
            using var content = Upload((Epub(audio, "Dune", "Frank Herbert"), "dune.epub"));
            using var response = await admin.PostAsync(Path($"/api/admin/libraries/{library}/uploads"), content, Token);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));

            Assert.Equal("Rejected", body.RootElement.GetProperty("files")[0].GetProperty("state").GetString());
            Assert.Equal("This library does not hold EPUB files.", body.RootElement.GetProperty("files")[0].GetProperty("error").GetString());
            Assert.Empty(Directory.EnumerateFileSystemEntries(audio.Combine("library")));
        }

        using var small = new TestDirectory("opdsy-uploads-");
        await using (var factory = CreateServer(small, managed: true, ("Opdsy:Uploads:MaxFileMegabytes", "1")))
        {
            using var admin = factory.CreateClient(Admin, AdminPassword);
            var library = await LibraryIdAsync(admin);
            var large = new byte[(1024 * 1024) + 10];
            "%PDF-"u8.CopyTo(large);
            using var content = Upload((large, "large.pdf"));
            using var response = await admin.PostAsync(Path($"/api/admin/libraries/{library}/uploads"), content, Token);
            using var json = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
            using var empty = await admin.PostAsync(Path($"/api/admin/libraries/{library}/uploads"), json, Token);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));

            Assert.Equal("The file is larger than 1 MB.", body.RootElement.GetProperty("files")[0].GetProperty("error").GetString());
            Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
            Assert.Empty(Directory.EnumerateFileSystemEntries(small.Combine("library")));
        }

        using var capped = new TestDirectory("opdsy-uploads-");
        await using (var factory = CreateServer(capped, managed: true, ("Opdsy:Uploads:MaxFileMegabytes", "1"), ("Opdsy:Uploads:MaxFiles", "1")))
        {
            using var admin = factory.CreateClient(Admin, AdminPassword);
            var library = await LibraryIdAsync(admin);
            var huge = new byte[3 * 1024 * 1024];
            "%PDF-"u8.CopyTo(huge);
            using var content = Upload((huge, "huge.pdf"));
            using var response = await admin.PostAsync(Path($"/api/admin/libraries/{library}/uploads"), content, Token);

            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
            Assert.Contains("up to 1 MB", await response.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Upload_names_that_clash_are_kept_apart_until_import()
    {
        using var books = new TestDirectory("opdsy-uploads-");
        await using var factory = CreateServer(books, managed: true);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var library = await LibraryIdAsync(admin);

        using var content = Upload(
            (Epub(books, "Dune", "Frank Herbert"), "book.epub"),
            (Epub(books, "Emma", "Jane Austen"), "book.epub"));
        using var response = await admin.PostAsync(Path($"/api/admin/libraries/{library}/uploads"), content, Token);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));

        Assert.Equal(["Frank Herbert/Dune.epub", "Jane Austen/Emma.epub"], body.RootElement.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("target").GetString()));
    }

    [Fact]
    public async Task Uploads_require_an_administrator()
    {
        using var books = new TestDirectory("opdsy-uploads-");
        await using var factory = CreateServer(books, managed: true);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var library = await LibraryIdAsync(admin);
        using (var user = await admin.PostAsJsonAsync(Path("/api/admin/users"), new { userName = "reader", password = "reader password 1", role = "reader" }, Token))
        {
            Assert.Equal(HttpStatusCode.Created, user.StatusCode);
        }

        using var reader = factory.CreateClient("reader", "reader password 1");
        using var content = Upload((Epub(books, "Dune", "Frank Herbert"), "dune.epub"));
        using var response = await reader.PostAsync(Path($"/api/admin/libraries/{library}/uploads"), content, Token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(Directory.EnumerateFileSystemEntries(books.Combine("library")));
    }

    private static Uri Path(string path) => new(path, UriKind.Relative);

    private static MultipartFormDataContent Upload(params (byte[] Bytes, string Name)[] files)
    {
        var content = new MultipartFormDataContent();
        foreach (var (bytes, name) in files)
        {
#pragma warning disable CA2000
            var part = new ByteArrayContent(bytes);
#pragma warning restore CA2000
            part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            content.Add(part, "files", name);
        }

        return content;
    }

    private static byte[] Epub(TestDirectory books, string title, string author)
    {
        var builder = new EpubBuilder { Title = title };
        builder.Authors.Clear();
        builder.Authors.Add(new EpubAuthor(author));
        var path = books.Combine(Guid.NewGuid().ToString("N") + ".epub");
        builder.WriteTo(path);
        var bytes = System.IO.File.ReadAllBytes(path);
        System.IO.File.Delete(path);
        return bytes;
    }

    private static OpdsyServerFactory CreateServer(TestDirectory books, bool managed, params (string Key, string Value)[] extra)
    {
        Directory.CreateDirectory(books.Combine("library"));
        var settings = new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Books",
            ["Opdsy:Libraries:0:Path"] = "library",
        };
        if (managed)
        {
            settings["Opdsy:Libraries:0:Mode"] = "Managed";
            settings["Opdsy:Libraries:0:Template"] = "{author}/{title}";
        }

        foreach (var (key, value) in extra)
        {
            settings[key] = value;
        }

        return new OpdsyServerFactory(settings);
    }

    private static async Task<int> LibraryIdAsync(HttpClient client)
    {
        using var body = JsonDocument.Parse(await client.GetStringAsync(Path("/api/admin/libraries"), Token));
        var items = body.RootElement.ValueKind == JsonValueKind.Array ? body.RootElement : body.RootElement.GetProperty("items");
        return items[0].GetProperty("id").GetInt32();
    }

    private static async Task WaitForTitleAsync(HttpClient client, string title)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            var publications = await client.GetStringAsync(Path("/api/admin/publications"), Token);
            if (publications.Contains($"\"{title}\"", StringComparison.Ordinal))
            {
                return;
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The upload was not scanned in time.");
    }
}
