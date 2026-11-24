using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Opdsy.Server.Testing;
using static Opdsy.Server.Host.Tests.OperationsTests;

namespace Opdsy.Server.Host.Tests;

public sealed class TransferTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";
    private const string ReaderPassword = "reader password one";
    private const string ProgressionType = "application/opds-progression+json";
    private const string Manifest = """{"format":"opdsy-server-export","version":1,"createdAt":"2026-01-01T00:00:00Z","serverVersion":null}""";
    private const string Hash = "AQAAAAIAAYagAAAAEHbbkVr0Z9vN7qVxSU+VKHPBdLaSbhsLQIMQh2oEBTH/aiqOg8Ns1ZJxsUOv1yr0Zw==";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_export_round_trips_into_a_fresh_server_and_unmatched_items_wait_for_a_scan()
    {
        using var sourceBooks = new TestDirectory("opdsy-transfer-");
        using var targetBooks = new TestDirectory("opdsy-transfer-");
        WriteBook(sourceBooks, "later.epub", "Later");
        byte[] archive;
        string appPassword;
        await using (var source = CreateServer(sourceBooks))
        {
            using var admin = source.CreateClient(Admin, AdminPassword);
            var libraryId = await WaitForLibraryAsync(admin, 2);
            using var reader = await CreateReaderAsync(source, admin, "reader", ReaderPassword);
            var readerId = await UserIdAsync(admin, "reader");
            using var created = await admin.PostAsJsonAsync(new Uri($"/api/admin/users/{Id(readerId)}/app-passwords", UriKind.Relative), new { name = "Phone" }, Token);
            using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Token));
            appPassword = createdBody.RootElement.GetProperty("password").GetString()!;
            var existing = await PublicationIdAsync(admin, "Existing");
            var later = await PublicationIdAsync(admin, "Later");
            using var progress = await PutProgressionAsync(reader, existing, 0.5);
            Assert.True(progress.IsSuccessStatusCode);
            using var favourite = await reader.PutAsync(new Uri($"/opds/v2/publications/{Id(existing)}/favourite", UriKind.Relative), null, Token);
            using var laterFavourite = await reader.PutAsync(new Uri($"/opds/v2/publications/{Id(later)}/favourite", UriKind.Relative), null, Token);
            Assert.Equal(HttpStatusCode.NoContent, favourite.StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, laterFavourite.StatusCode);
            using var folderFavourite = await reader.PutAsync(new Uri($"/opds/v2/favourites/folders/{Id(libraryId)}/", UriKind.Relative), null, Token);
            Assert.Equal(HttpStatusCode.NoContent, folderFavourite.StatusCode);
            using var annotation = await PutAnnotationAsync(reader, existing);
            Assert.Equal(HttpStatusCode.Created, annotation.StatusCode);
            await EditTitleAsync(admin, existing, "Edited title");
            await EditTitleAsync(admin, later, "Later edited");
            using var settings = await admin.PutAsJsonAsync(new Uri("/api/admin/settings", UriKind.Relative), new { updateChecks = true }, Token);
            using var access = await admin.PutAsJsonAsync(new Uri($"/api/admin/libraries/{Id(libraryId)}/access", UriKind.Relative), new { restricted = true, allowAnonymous = false, userIds = new[] { readerId } }, Token);
            Assert.Equal(HttpStatusCode.OK, settings.StatusCode);
            Assert.True(access.IsSuccessStatusCode);

            using var export = await admin.GetAsync(new Uri("/api/admin/export", UriKind.Relative), Token);
            Assert.Equal(HttpStatusCode.OK, export.StatusCode);
            Assert.Equal("application/zip", export.Content.Headers.ContentType?.MediaType);
            Assert.StartsWith("opdsy-export-", export.Content.Headers.ContentDisposition?.FileNameStar ?? export.Content.Headers.ContentDisposition?.FileName, StringComparison.Ordinal);
            archive = await export.Content.ReadAsByteArrayAsync(Token);

            using var userProgress = await admin.GetAsync(new Uri($"/api/admin/users/{Id(readerId)}/progress", UriKind.Relative), Token);
            using var userProgressBody = JsonDocument.Parse(await userProgress.Content.ReadAsStringAsync(Token));
            using var noUser = await admin.GetAsync(new Uri("/api/admin/users/9999/progress", UriKind.Relative), Token);
            using var readerExport = await reader.GetAsync(new Uri("/api/admin/export", UriKind.Relative), Token);
            Assert.Equal(HttpStatusCode.OK, userProgress.StatusCode);
            Assert.Equal("reader", userProgressBody.RootElement.GetProperty("userName").GetString());
            var entry = Assert.Single(userProgressBody.RootElement.GetProperty("progress").EnumerateArray());
            Assert.Equal("Edited title", entry.GetProperty("title").GetString());
            Assert.Equal(0.5, entry.GetProperty("progression").GetDouble());
            Assert.Equal(HttpStatusCode.NotFound, noUser.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, readerExport.StatusCode);
        }

        var text = ArchiveText(archive);
        Assert.Equal(["annotations.json", "configuration.json", "favourites.json", "folder-favourites.json", "manifest.json", "metadata.json", "progress.json", "users.json"], text.Keys.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(ReaderPassword, string.Concat(text.Values), StringComparison.Ordinal);
        Assert.DoesNotContain(AdminPassword, string.Concat(text.Values), StringComparison.Ordinal);
        Assert.DoesNotContain(appPassword, string.Concat(text.Values), StringComparison.Ordinal);
        Assert.Contains("passwordHash", text["users.json"], StringComparison.Ordinal);

        await using var target = CreateServer(targetBooks);
        using var targetAdmin = target.CreateClient(Admin, AdminPassword);
        var targetLibrary = await WaitForLibraryAsync(targetAdmin);

        using var summary = await ImportAsync(targetAdmin, archive);
        var summaryText = await summary.Content.ReadAsStringAsync(Token);
        Assert.True(summary.StatusCode == HttpStatusCode.OK, summaryText);
        using var summaryBody = JsonDocument.Parse(summaryText);
        Assert.Equal(1, summaryBody.RootElement.GetProperty("usersImported").GetInt32());
        Assert.Equal(["admin"], summaryBody.RootElement.GetProperty("usersSkipped").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(1, summaryBody.RootElement.GetProperty("metadataImported").GetInt32());
        Assert.Equal(1, summaryBody.RootElement.GetProperty("progressImported").GetInt32());
        Assert.Equal(2, summaryBody.RootElement.GetProperty("favouritesImported").GetInt32());
        Assert.Equal(1, summaryBody.RootElement.GetProperty("annotationsImported").GetInt32());
        Assert.Equal(2, summaryBody.RootElement.GetProperty("pending").GetInt32());

        using var targetReader = target.CreateClient("reader", ReaderPassword);
        using var targetApp = target.CreateClient("reader", appPassword);
        var targetExisting = await PublicationIdAsync(targetAdmin, "Edited");
        using var readerFeed = await targetReader.GetAsync(new Uri("/opds/v2/", UriKind.Relative), Token);
        using var appFeed = await targetApp.GetAsync(new Uri("/opds/v2/", UriKind.Relative), Token);
        using var position = await targetReader.GetAsync(new Uri($"/opds/v2/publications/{Id(targetExisting)}/progression", UriKind.Relative), Token);
        using var positionBody = JsonDocument.Parse(await position.Content.ReadAsStringAsync(Token));
        using var targetAccess = await targetAdmin.GetAsync(new Uri($"/api/admin/libraries/{Id(targetLibrary)}/access", UriKind.Relative), Token);
        using var targetAccessBody = JsonDocument.Parse(await targetAccess.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, readerFeed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, appFeed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, position.StatusCode);
        Assert.Equal(0.5, positionBody.RootElement.GetProperty("progression").GetDouble());
        Assert.True(targetAccessBody.RootElement.GetProperty("restricted").GetBoolean());
        Assert.Equal(["Edited title"], await FavouriteTitlesAsync(targetReader));
        using (var favourites = JsonDocument.Parse(await targetReader.GetStringAsync(new Uri("/opds/v2/favourites", UriKind.Relative), Token)))
        {
            var folder = Assert.Single(favourites.RootElement.GetProperty("navigation").EnumerateArray());
            Assert.EndsWith($"/opds/v2/libraries/{Id(targetLibrary)}/folders", folder.GetProperty("href").GetString(), StringComparison.Ordinal);
        }

        using var annotations = JsonDocument.Parse(await targetReader.GetStringAsync(new Uri("/opds/v2/annotations", UriKind.Relative), Token));
        var imported = Assert.Single(annotations.RootElement.GetProperty("first").GetProperty("items").EnumerateArray());
        Assert.Equal("Moved", imported.GetProperty("body").GetProperty("value").GetString());

        WriteBook(targetBooks, "later.epub", "Later");
        using (await targetAdmin.PostAsync(new Uri("/api/admin/scans", UriKind.Relative), null, Token))
        {
        }

        await WaitUntilAsync(async () => await TitleExistsAsync(targetAdmin, "Later edited"));
        await WaitUntilAsync(async () => !File.Exists(Path.Combine(target.ConfigDirectory, "transfer", "pending.json")) || (await File.ReadAllTextAsync(Path.Combine(target.ConfigDirectory, "transfer", "pending.json"), Token)).Contains("\"metadata\": []", StringComparison.Ordinal));

        await WaitUntilAsync(async () => (await FavouriteTitlesAsync(targetReader)).Count == 2);

        using var again = await ImportAsync(targetAdmin, archive);
        using var againBody = JsonDocument.Parse(await again.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(0, againBody.RootElement.GetProperty("usersImported").GetInt32());
        Assert.Equal(0, againBody.RootElement.GetProperty("metadataImported").GetInt32());
        Assert.Equal(0, againBody.RootElement.GetProperty("progressImported").GetInt32());
        Assert.Equal(0, againBody.RootElement.GetProperty("favouritesImported").GetInt32());
        Assert.Equal(0, againBody.RootElement.GetProperty("annotationsImported").GetInt32());
        Assert.Equal(0, againBody.RootElement.GetProperty("pending").GetInt32());

        using var audit = await targetAdmin.GetAsync(new Uri("/api/admin/audit", UriKind.Relative), Token);
        Assert.Contains("data.imported", await audit.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hostile_or_invalid_archives_are_rejected_without_changes()
    {
        using var books = new TestDirectory("opdsy-transfer-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);
        using var reader = await CreateReaderAsync(factory, admin, "reader", ReaderPassword);

        using var valid = await ImportAsync(admin, Zip(Valid()));
        Assert.True(valid.StatusCode == HttpStatusCode.OK, await valid.Content.ReadAsStringAsync(Token));
        using var forbidden = await ImportAsync(reader, Zip(Valid()));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var empty = await ImportAsync(admin, []);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, empty.StatusCode);

        var cases = new List<byte[]>
        {
            Encoding.UTF8.GetBytes("not a zip file"),
            Zip(Renamed("manifest.json", "../manifest.json")),
            Zip(Renamed("users.json", "/etc/users.json")),
            Zip(Valid().Append(("extra.txt", "hello"))),
            Zip(Valid().Append(("users.json", "[]"))),
            Zip(Valid().Where(e => e.Name != "progress.json")),
            Zip(Replaced("manifest.json", Manifest.Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal))),
            Zip(Replaced("manifest.json", Manifest.Replace("opdsy-server-export", "something-else", StringComparison.Ordinal))),
            Zip(Replaced("users.json", User("mallory", Hash, extra: ",\"password\":\"plain text\""))),
            Zip(Replaced("users.json", User("mallory", "plain text password"))),
            Zip(Replaced("users.json", User("mal:lory", Hash))),
            Zip(Replaced("users.json", "{\"not\":\"a list\"}")),
            Zip(Replaced("progress.json", """[{"userName":"reader","library":"Books","path":"../../etc/passwd","document":null,"page":null,"progression":0.5,"isFinished":false,"modified":"2026-01-01T00:00:00Z"}]""")),
            Zip(Replaced("progress.json", """[{"userName":"reader","library":"Books","path":"existing.epub","document":null,"page":null,"progression":7,"isFinished":false,"modified":"2026-01-01T00:00:00Z"}]""")),
            Zip(Valid().Append(("favourites.json", """[{"userName":"reader","library":"Books","path":"../secret.epub","addedAt":"2026-01-01T00:00:00Z"}]"""))),
            Zip(Valid().Append(("folder-favourites.json", """[{"userName":"reader","library":"Books","path":"../secret","addedAt":"2026-01-01T00:00:00Z"}]"""))),
            Zip(Replaced("configuration.json", """{"libraries":[],"settings":[{"key":"secret.thing","value":"x"}]}""")),
            Zip(Replaced("metadata.json", """[{"library":"Books","path":"existing.epub","override":null,"history":[{"kind":"exploded","override":null,"editedBy":null,"editedAt":"2026-01-01T00:00:00Z"}]}]""")),
        };

        for (var index = 0; index < cases.Count; index++)
        {
            using var response = await ImportAsync(admin, cases[index]);
            var body = await response.Content.ReadAsStringAsync(Token);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"Case {index.ToString(CultureInfo.InvariantCulture)}: {body}");
            Assert.Contains("\"errors\"", body, StringComparison.Ordinal);
        }

        Assert.Equal(["admin", "reader"], await UserNamesAsync(admin));
    }

    [Fact]
    public void A_bomb_entry_larger_than_the_limit_is_rejected_while_reading()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in Valid().Where(e => e.Name != "users.json"))
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(content);
            }

            using var stream = zip.CreateEntry("users.json", CompressionLevel.SmallestSize).Open();
            stream.Write("["u8);
            var block = new byte[1024 * 1024];
            Array.Fill(block, (byte)' ');
            for (var i = 0; i <= Opdsy.Server.Admin.Transfer.TransferArchive.MaxEntryBytes / block.Length; i++)
            {
                stream.Write(block);
            }

            stream.Write("]"u8);
        }

        buffer.Position = 0;
        var error = Assert.Throws<Opdsy.Server.Admin.Transfer.TransferException>(() => Opdsy.Server.Admin.Transfer.TransferArchive.Read(buffer));
        Assert.Contains("users.json", error.Message, StringComparison.Ordinal);
    }

    private static async Task<HttpResponseMessage> PutAnnotationAsync(HttpClient client, int publicationId)
    {
        using var publication = JsonDocument.Parse(await client.GetStringAsync(new Uri($"/opds/v2/publications/{Id(publicationId)}", UriKind.Relative), Token));
        var scope = publication.RootElement.GetProperty("metadata").GetProperty("identifier").GetString();
        var id = Guid.NewGuid();
        var created = DateTimeOffset.UtcNow.AddMinutes(-1).ToString("O", CultureInfo.InvariantCulture);
        var body = $$$"""{"@context":"http://www.w3.org/ns/anno.jsonld","id":"urn:uuid:{{{id}}}","type":"Annotation","created":"{{{created}}}","target":{"scope":"{{{scope}}}"},"body":{"type":"TextualBody","value":"Moved"}}""";
        using var content = new StringContent(body, Encoding.UTF8, "application/ld+json");
        return await client.PutAsync(new Uri($"/opds/v2/annotations/{id}", UriKind.Relative), content, Token);
    }

    private static async Task<List<string?>> FavouriteTitlesAsync(HttpClient client)
    {
        using var feed = JsonDocument.Parse(await client.GetStringAsync(new Uri("/opds/v2/favourites", UriKind.Relative), Token));
        return feed.RootElement.TryGetProperty("publications", out var items)
            ? [.. items.EnumerateArray().Select(p => p.GetProperty("metadata").GetProperty("title").GetString()).Order(StringComparer.Ordinal)]
            : [];
    }

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static void WriteBook(TestDirectory books, string name, string title)
    {
        Directory.CreateDirectory(books.Combine("library"));
        new EpubBuilder { Title = title }.WriteTo(books.Combine("library", name));
    }

    private static List<(string Name, string Content)> Valid() =>
    [
        ("manifest.json", Manifest),
        ("configuration.json", """{"libraries":[],"settings":[]}"""),
        ("users.json", "[]"),
        ("metadata.json", "[]"),
        ("progress.json", "[]"),
    ];

    private static IEnumerable<(string Name, string Content)> Renamed(string name, string to) => Valid().Select(e => e.Name == name ? (to, e.Content) : e);

    private static IEnumerable<(string Name, string Content)> Replaced(string name, string content) => Valid().Select(e => e.Name == name ? (e.Name, content) : e);

    private static string User(string name, string hash, string extra = "") =>
        $$"""[{"userName":"{{name}}","passwordHash":"{{hash}}","isAdmin":false,"isDisabled":false,"createdAt":"2026-01-01T00:00:00Z","libraries":[],"appPasswords":[]{{extra}}}]""";

    private static byte[] Zip(IEnumerable<(string Name, string Content)> entries)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(content);
            }
        }

        return buffer.ToArray();
    }

    private static Dictionary<string, string> ArchiveText(byte[] archive)
    {
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        return zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var reader = new StreamReader(e.Open());
            return reader.ReadToEnd();
        }, StringComparer.Ordinal);
    }

    private static async Task<HttpResponseMessage> ImportAsync(HttpClient client, byte[] archive)
    {
        using var content = new ByteArrayContent(archive);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        return await client.PostAsync(new Uri("/api/admin/import", UriKind.Relative), content, Token);
    }

    private static async Task<HttpResponseMessage> PutProgressionAsync(HttpClient client, int id, double progression)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, new Uri($"/opds/v2/publications/{Id(id)}/progression", UriKind.Relative));
        var body = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["modified"] = "2026-01-02T03:04:05Z",
            ["progression"] = progression,
            ["device"] = new Dictionary<string, string> { ["id"] = "urn:uuid:7a0b1d2c-0000-4000-8000-000000000001", ["name"] = "Test reader" },
        });
        request.Content = new StringContent(body, Encoding.UTF8);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(ProgressionType);
        return await client.SendAsync(request, Token);
    }

    private static async Task EditTitleAsync(HttpClient admin, int id, string title)
    {
        using var response = await admin.PutAsJsonAsync(new Uri($"/api/admin/publications/{Id(id)}/metadata", UriKind.Relative), new { title }, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<int> PublicationIdAsync(HttpClient admin, string query)
    {
        using var response = await admin.GetAsync(new Uri($"/api/admin/publications?q={Uri.EscapeDataString(query)}", UriKind.Relative), Token);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        return body.RootElement.GetProperty("items")[0].GetProperty("id").GetInt32();
    }

    private static async Task<bool> TitleExistsAsync(HttpClient admin, string title)
    {
        using var response = await admin.GetAsync(new Uri($"/api/admin/publications?q={Uri.EscapeDataString(title)}", UriKind.Relative), Token);
        var text = await response.Content.ReadAsStringAsync(Token);
        return text.Contains(title, StringComparison.Ordinal);
    }

    private static async Task<int> UserIdAsync(HttpClient admin, string userName)
    {
        using var response = await admin.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        return body.RootElement.EnumerateArray().Single(u => u.GetProperty("userName").GetString() == userName).GetProperty("id").GetInt32();
    }

    private static async Task<List<string?>> UserNamesAsync(HttpClient admin)
    {
        using var response = await admin.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        return [.. body.RootElement.EnumerateArray().Select(u => u.GetProperty("userName").GetString()).Order(StringComparer.Ordinal)];
    }
}
