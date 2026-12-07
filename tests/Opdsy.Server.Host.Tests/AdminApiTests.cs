using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Admin.Maintenance;
using Opdsy.Server.Admin.Updates;
using Opdsy.Server.Auth;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Host.Web;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Host.Tests;

public sealed class AdminApiTests
{
    private const string Admin = "admin";
    private const string AdminPassword = "correct horse battery";

    private static readonly string[] FavouriteTags = ["favourite"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_response_carries_security_headers_and_admin_pages_a_strict_policy()
    {
        using var books = new TestDirectory("opdsy-admin-");
        using var ui = new TestDirectory("opdsy-admin-ui-");
        await File.WriteAllTextAsync(ui.Combine("index.html"), "<!doctype html><title>OPDSy</title>", Token);
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:AdminUiDirectory"] = ui.Path });
        using var anonymous = factory.CreateClient();

        using var admin = await anonymous.GetAsync(new Uri("/admin/libraries", UriKind.Relative), Token);
        using var opds = await anonymous.GetAsync(new Uri("/opds/v2", UriKind.Relative), Token);
        using var api = await anonymous.GetAsync(new Uri("/api/session", UriKind.Relative), Token);
        using var asset = await anonymous.GetAsync(new Uri("/admin/assets/missing.js", UriKind.Relative), Token);
        using var root = await anonymous.GetAsync(new Uri("/admin/", UriKind.Relative), Token);
        using var direct = factory.CreateDefaultClient();
        using var bare = await direct.GetAsync(new Uri("/admin", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
        Assert.Contains("<title>OPDSy</title>", await admin.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        var csp = string.Join(';', admin.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'self'", csp, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("media-src 'self' blob:", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-inline", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-eval", csp, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, asset.StatusCode);
        Assert.Equal(HttpStatusCode.OK, root.StatusCode);
        Assert.Contains("<title>OPDSy</title>", await root.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, bare.StatusCode);
        Assert.Equal("/admin/", bare.Headers.Location!.OriginalString);
        Assert.Equal("same-origin", admin.Headers.GetValues("Cross-Origin-Resource-Policy").Single());
        Assert.Equal("same-origin", api.Headers.GetValues("Cross-Origin-Resource-Policy").Single());
        Assert.False(opds.Headers.Contains("Cross-Origin-Resource-Policy"));
        foreach (var response in new[] { admin, opds, api, asset })
        {
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
            Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
            Assert.True(response.Headers.Contains("Content-Security-Policy"));
        }
    }

    [Fact]
    public async Task Static_assets_and_atom_feeds_are_compressed_but_api_responses_are_not()
    {
        using var books = new TestDirectory("opdsy-admin-");
        using var ui = new TestDirectory("opdsy-admin-ui-");
        Directory.CreateDirectory(ui.Combine("assets"));
        await File.WriteAllTextAsync(ui.Combine("assets", "app.js"), string.Concat(Enumerable.Repeat("console.log('opdsy');", 200)), Token);
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:AdminUiDirectory"] = ui.Path });
        using var client = factory.CreateClient(Admin, AdminPassword);
        client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("br, gzip");

        using var asset = await client.GetAsync(new Uri("/admin/assets/app.js", UriKind.Relative), Token);
        using var atom = await client.GetAsync(new Uri("/opds/v1.2", UriKind.Relative), Token);
        using var api = await client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        using var feed = await client.GetAsync(new Uri("/opds/v2", UriKind.Relative), Token);

        Assert.Equal("br", Assert.Single(asset.Content.Headers.ContentEncoding));
        Assert.Equal(HttpStatusCode.OK, atom.StatusCode);
        Assert.Equal("br", Assert.Single(atom.Content.Headers.ContentEncoding));
        Assert.Equal(HttpStatusCode.OK, api.StatusCode);
        Assert.Empty(api.Content.Headers.ContentEncoding);
        Assert.Equal(HttpStatusCode.OK, feed.StatusCode);
        Assert.Empty(feed.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task The_root_redirects_to_the_web_library_and_branding_is_served()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books);
        using var client = factory.CreateDefaultClient(new Uri("https://localhost"));

        using var root = await client.GetAsync(new Uri("/", UriKind.Relative), Token);
        using var icon = await client.GetAsync(new Uri("/branding/icon", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Redirect, root.StatusCode);
        Assert.Equal("/library/", root.Headers.Location!.OriginalString);
        Assert.True(icon.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound);
    }

    [Fact]
    public void The_header_icon_prefers_svg_then_the_cropped_logo_then_the_launcher_icon()
    {
        using var branding = new TestDirectory("opdsy-branding-");
        Assert.Null(AdminUi.ResolveIcon(branding.Path));

        File.WriteAllBytes(branding.Combine("icon.png"), [1]);
        Assert.Equal((branding.Combine("icon.png"), "image/png"), AdminUi.ResolveIcon(branding.Path));

        File.WriteAllBytes(branding.Combine("logo.png"), [1]);
        Assert.Equal((branding.Combine("logo.png"), "image/png"), AdminUi.ResolveIcon(branding.Path));

        File.WriteAllBytes(branding.Combine("icon.svg"), [1]);
        Assert.Equal((branding.Combine("icon.svg"), "image/svg+xml"), AdminUi.ResolveIcon(branding.Path));
    }

    [Fact]
    public async Task Admin_api_requires_an_administrator()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);
        using (var created = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName = "reader", password = "reader password 1" }, Token))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        using var anonymous = factory.CreateClient();
        using var reader = factory.CreateClient("reader", "reader password 1");
        foreach (var path in new[] { "libraries", "scans", "publications", "files?state=missing", "health", "settings", "logs", "update" })
        {
            using var a = await anonymous.GetAsync(new Uri("/api/admin/" + path, UriKind.Relative), Token);
            using var r = await reader.GetAsync(new Uri("/api/admin/" + path, UriKind.Relative), Token);
            using var ok = await admin.GetAsync(new Uri("/api/admin/" + path, UriKind.Relative), Token);
            Assert.Equal(HttpStatusCode.Unauthorized, a.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        using var openApiReader = await reader.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), Token);
        using var openApi = await admin.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), Token);
        using var scalar = await admin.GetAsync(new Uri("/scalar/v1", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.Forbidden, openApiReader.StatusCode);
        Assert.Equal(HttpStatusCode.OK, openApi.StatusCode);
        var document = await openApi.Content.ReadAsStringAsync(Token);
        Assert.Contains("/api/admin/libraries", document, StringComparison.Ordinal);
        Assert.DoesNotContain("/opds/", document, StringComparison.Ordinal);
        Assert.True(scalar.StatusCode == HttpStatusCode.OK, scalar.StatusCode.ToString() + " " + scalar.Headers.Location);
        var page = await scalar.Content.ReadAsStringAsync(Token);
        Assert.Contains("nonce=", page, StringComparison.Ordinal);
        var scalarCsp = string.Join(';', scalar.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("'nonce-", scalarCsp, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Administrators_can_manage_libraries_and_request_scans()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var configuredId = await WaitForLibraryAsync(admin);
        Directory.CreateDirectory(books.Combine("comics"));

        using var list = await admin.GetAsync(new Uri("/api/admin/libraries", UriKind.Relative), Token);
        using var listBody = JsonDocument.Parse(await list.Content.ReadAsStringAsync(Token));
        var configured = listBody.RootElement[0];
        Assert.False(configured.GetProperty("editable").GetBoolean());
        Assert.Equal(1, configured.GetProperty("counts").GetProperty("publications").GetInt32());
        Assert.Equal("https://localhost/opds/v2/libraries/" + Id(configuredId), configured.GetProperty("opds").GetProperty("v2").GetString());
        Assert.Equal("https://localhost/opds/v1.2/libraries/" + Id(configuredId), configured.GetProperty("opds").GetProperty("v1").GetString());
        Assert.NotEqual(JsonValueKind.Null, configured.GetProperty("lastScan").GetProperty("completedAt").ValueKind);

        using var readOnly = await admin.PutAsJsonAsync(new Uri($"/api/admin/libraries/{Id(configuredId)}", UriKind.Relative), new { name = "Renamed", path = "library" }, Token);
        using var invalid = await admin.PostAsJsonAsync(new Uri("/api/admin/libraries", UriKind.Relative), new { name = "", path = "../outside" }, Token);
        using var created = await admin.PostAsJsonAsync(new Uri("/api/admin/libraries", UriKind.Relative), new { name = "Comics", path = "comics", mode = "Filesystem" }, Token);
        Assert.Equal(HttpStatusCode.Conflict, readOnly.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Token));
        using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Token));
        var id = createdBody.RootElement.GetProperty("id").GetInt32();
        Assert.True(File.Exists(Path.Combine(factory.ConfigDirectory, "libraries.json")));

        using var updated = await admin.PutAsJsonAsync(new Uri($"/api/admin/libraries/{Id(id)}", UriKind.Relative), new { name = "Graphic novels", path = "comics", skipSubfolderMatching = true, excludeFromAuthors = true }, Token);
        using var scan = await admin.PostAsync(new Uri($"/api/admin/libraries/{Id(id)}/scan", UriKind.Relative), null, Token);
        using var scanMissing = await admin.PostAsync(new Uri("/api/admin/libraries/999/scan", UriKind.Relative), null, Token);
        using var scanAll = await admin.PostAsync(new Uri("/api/admin/scans", UriKind.Relative), null, Token);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        using (var listed = JsonDocument.Parse(await admin.GetStringAsync(new Uri("/api/admin/libraries", UriKind.Relative), Token)))
        {
            Assert.True(listed.RootElement.EnumerateArray().Single(l => l.GetProperty("id").GetInt32() == id).GetProperty("skipSubfolderMatching").GetBoolean());
            Assert.True(listed.RootElement.EnumerateArray().Single(l => l.GetProperty("id").GetInt32() == id).GetProperty("excludeFromAuthors").GetBoolean());
        }

        Assert.Contains("\"skipSubfolderMatching\": true", await File.ReadAllTextAsync(Path.Combine(factory.ConfigDirectory, "libraries.json"), Token), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"excludeFromAuthors\": true", await File.ReadAllTextAsync(Path.Combine(factory.ConfigDirectory, "libraries.json"), Token), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Accepted, scan.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, scanMissing.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, scanAll.StatusCode);

        using var scans = await admin.GetAsync(new Uri($"/api/admin/scans?libraryId={Id(configuredId)}", UriKind.Relative), Token);
        using var scansBody = JsonDocument.Parse(await scans.Content.ReadAsStringAsync(Token));
        Assert.True(scansBody.RootElement.GetProperty("history").GetArrayLength() >= 1);

        using var renamed = await admin.GetAsync(new Uri("/api/admin/libraries", UriKind.Relative), Token);
        Assert.Contains("Graphic novels", await renamed.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        using var deleted = await admin.DeleteAsync(new Uri($"/api/admin/libraries/{Id(id)}", UriKind.Relative), Token);
        using var deletedAgain = await admin.DeleteAsync(new Uri($"/api/admin/libraries/{Id(id)}", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deletedAgain.StatusCode);
        using var feed = await admin.GetAsync(new Uri("/opds/v2/libraries", UriKind.Relative), Token);
        Assert.DoesNotContain("Graphic novels", await feed.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Administrators_can_reorder_libraries()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var configuredId = await WaitForLibraryAsync(admin);
        Directory.CreateDirectory(books.Combine("comics"));
        using var created = await admin.PostAsJsonAsync(new Uri("/api/admin/libraries", UriKind.Relative), new { name = "Comics", path = "comics", mode = "Filesystem" }, Token);
        using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Token));
        var comicsId = createdBody.RootElement.GetProperty("id").GetInt32();
        Assert.Equal([configuredId, comicsId], await LibraryIdsAsync(admin, "/api/admin/libraries"));

        using var incomplete = await admin.PutAsJsonAsync(new Uri("/api/admin/libraries/order", UriKind.Relative), new { ids = new[] { comicsId } }, Token);
        using var duplicated = await admin.PutAsJsonAsync(new Uri("/api/admin/libraries/order", UriKind.Relative), new { ids = new[] { comicsId, comicsId } }, Token);
        using var reordered = await admin.PutAsJsonAsync(new Uri("/api/admin/libraries/order", UriKind.Relative), new { ids = new[] { comicsId, configuredId } }, Token);
        Assert.Equal(HttpStatusCode.BadRequest, incomplete.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, duplicated.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, reordered.StatusCode);
        Assert.Equal([comicsId, configuredId], await LibraryIdsAsync(admin, "/api/admin/libraries"));
        using var feed = await admin.GetAsync(new Uri("/opds/v2/libraries", UriKind.Relative), Token);
        using var feedBody = JsonDocument.Parse(await feed.Content.ReadAsStringAsync(Token));
        Assert.Equal(["Comics", "Books"], feedBody.RootElement.GetProperty("navigation").EnumerateArray().Select(n => n.GetProperty("title").GetString()));
    }

    private static async Task<int[]> LibraryIdsAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Token);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        return [.. body.RootElement.EnumerateArray().Select(l => l.GetProperty("id").GetInt32())];
    }

    [Fact]
    public async Task Administrators_can_edit_metadata_roll_back_and_replace_covers()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);

        using var search = await admin.GetAsync(new Uri("/api/admin/publications?q=Exist", UriKind.Relative), Token);
        using var searchBody = JsonDocument.Parse(await search.Content.ReadAsStringAsync(Token));
        var item = searchBody.RootElement.GetProperty("items")[0];
        var id = item.GetProperty("id").GetInt32();
        var path = $"/api/admin/publications/{Id(id)}";

        using var edit = await admin.PutAsJsonAsync(new Uri(path + "/metadata", UriKind.Relative), new { title = "Edited title", tags = FavouriteTags }, Token);
        using var second = await admin.PutAsJsonAsync(new Uri(path + "/metadata", UriKind.Relative), new { title = "Second title" }, Token);
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        using var history = await admin.GetAsync(new Uri(path + "/metadata/history", UriKind.Relative), Token);
        using var historyBody = JsonDocument.Parse(await history.Content.ReadAsStringAsync(Token));
        var first = historyBody.RootElement.EnumerateArray().Single(e => e.GetProperty("override").ValueKind == JsonValueKind.Object && e.GetProperty("override").GetProperty("title").GetString() == "Edited title");
        Assert.Equal(Admin, first.GetProperty("editedBy").GetString());
        using var rollback = await admin.PostAsync(new Uri($"{path}/metadata/history/{first.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture)}/rollback", UriKind.Relative), null, Token);
        using var badRollback = await admin.PostAsync(new Uri(path + "/metadata/history/99999/rollback", UriKind.Relative), null, Token);
        Assert.Equal(HttpStatusCode.OK, rollback.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, badRollback.StatusCode);

        using var detail = await admin.GetAsync(new Uri(path, UriKind.Relative), Token);
        using var detailBody = JsonDocument.Parse(await detail.Content.ReadAsStringAsync(Token));
        Assert.Equal("Edited title", detailBody.RootElement.GetProperty("metadata").GetProperty("effective").GetProperty("title").GetString());

        using var png = new ByteArrayContent(TestImages.Png(600, 900));
        png.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        using var cover = await admin.PutAsync(new Uri(path + "/cover", UriKind.Relative), png, Token);
        using var junk = new ByteArrayContent(Encoding.UTF8.GetBytes("not an image"));
        using var badCover = await admin.PutAsync(new Uri(path + "/cover", UriKind.Relative), junk, Token);
        using var image = await admin.GetAsync(new Uri(path + "/cover", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.NoContent, cover.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badCover.StatusCode);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        using var reset = await admin.DeleteAsync(new Uri(path + "/cover", UriKind.Relative), Token);
        using var clear = await admin.DeleteAsync(new Uri(path + "/metadata", UriKind.Relative), Token);
        using var missing = await admin.GetAsync(new Uri("/api/admin/publications/99999", UriKind.Relative), Token);
        using var badState = await admin.GetAsync(new Uri("/api/admin/files?state=sideways", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.OK, clear.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badState.StatusCode);
    }

    [Theory]
    [InlineData(5.5, null)]
    [InlineData(0, null)]
    [InlineData(4, 0)]
    public async Task Out_of_range_ratings_are_rejected(double value, int? count)
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);
        using var search = await admin.GetAsync(new Uri("/api/admin/publications?q=Exist", UriKind.Relative), Token);
        using var searchBody = JsonDocument.Parse(await search.Content.ReadAsStringAsync(Token));
        var id = searchBody.RootElement.GetProperty("items")[0].GetProperty("id").GetInt32();

        using var edit = await admin.PutAsJsonAsync(new Uri($"/api/admin/publications/{Id(id)}/metadata", UriKind.Relative), new { rating = new { value, count } }, Token);

        Assert.Equal(HttpStatusCode.BadRequest, edit.StatusCode);
    }

    [Fact]
    public async Task Missing_and_unindexed_files_are_listed()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var id = await WaitForLibraryAsync(admin);
        await File.WriteAllTextAsync(books.Combine("library", "broken.epub"), "not a zip", Token);

        using (var scan = await admin.PostAsync(new Uri($"/api/admin/libraries/{Id(id)}/scan", UriKind.Relative), null, Token))
        {
            Assert.Equal(HttpStatusCode.Accepted, scan.StatusCode);
        }

        var found = false;
        for (var attempt = 0; attempt < 150 && !found; attempt++)
        {
            using var response = await admin.GetAsync(new Uri("/api/admin/files?state=unindexed", UriKind.Relative), Token);
            found = (await response.Content.ReadAsStringAsync(Token)).Contains("broken.epub", StringComparison.Ordinal);
            await Task.Delay(found ? 0 : 100, Token);
        }

        using var missing = await admin.GetAsync(new Uri("/api/admin/files?state=missing", UriKind.Relative), Token);
        using var stale = await admin.GetAsync(new Uri("/api/admin/files?state=stale", UriKind.Relative), Token);
        Assert.True(found);
        Assert.Equal(HttpStatusCode.OK, missing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
    }

    [Fact]
    public async Task Missing_file_records_can_be_cleared()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var id = await WaitForLibraryAsync(admin);
        var broken = books.Combine("library", "broken.epub");
        await File.WriteAllTextAsync(broken, "not a zip", Token);
        Assert.True(await ScanUntilListedAsync(admin, id, "unindexed"));
        File.Delete(broken);
        Assert.True(await ScanUntilListedAsync(admin, id, "missing"));

        using var listed = JsonDocument.Parse(await admin.GetStringAsync(new Uri("/api/admin/files?state=missing", UriKind.Relative), Token));
        var fileId = listed.RootElement.GetProperty("items").EnumerateArray().First(f => f.GetProperty("relativePath").GetString() == "broken.epub").GetProperty("id").GetInt32();
        using var cleared = await admin.DeleteAsync(new Uri($"/api/admin/files/{Id(fileId)}", UriKind.Relative), Token);
        using var again = await admin.DeleteAsync(new Uri($"/api/admin/files/{Id(fileId)}", UriKind.Relative), Token);
        using var all = await admin.DeleteAsync(new Uri($"/api/admin/files/missing?libraryId={Id(id)}", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal(HttpStatusCode.OK, all.StatusCode);
        Assert.DoesNotContain("broken.epub", await admin.GetStringAsync(new Uri("/api/admin/files?state=missing", UriKind.Relative), Token), StringComparison.Ordinal);
        Assert.Contains("files.missing-cleared", await admin.GetStringAsync(new Uri("/api/admin/audit", UriKind.Relative), Token), StringComparison.Ordinal);
    }

    private static async Task<bool> ScanUntilListedAsync(HttpClient admin, int libraryId, string state)
    {
        using (var scan = await admin.PostAsync(new Uri($"/api/admin/libraries/{Id(libraryId)}/scan", UriKind.Relative), null, Token))
        {
            Assert.Equal(HttpStatusCode.Accepted, scan.StatusCode);
        }

        for (var attempt = 0; attempt < 150; attempt++)
        {
            var body = await admin.GetStringAsync(new Uri($"/api/admin/files?state={state}", UriKind.Relative), Token);
            if (body.Contains("broken.epub", StringComparison.Ordinal))
            {
                return true;
            }

            await Task.Delay(100, Token);
        }

        return false;
    }

    [Fact]
    public async Task Health_settings_and_logs_are_reported()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);
        await WaitForLibraryAsync(admin);

        using var health = await admin.GetAsync(new Uri("/api/admin/health", UriKind.Relative), Token);
        using var healthBody = JsonDocument.Parse(await health.Content.ReadAsStringAsync(Token));
        Assert.Equal("healthy", healthBody.RootElement.GetProperty("status").GetString());
        Assert.True(healthBody.RootElement.GetProperty("database").GetBoolean());
        Assert.True(healthBody.RootElement.GetProperty("libraries")[0].GetProperty("mounted").GetBoolean());

        using var logs = await admin.GetAsync(new Uri("/api/admin/logs?level=Information&limit=50", UriKind.Relative), Token);
        using var logsBody = JsonDocument.Parse(await logs.Content.ReadAsStringAsync(Token));
        Assert.True(logsBody.RootElement.GetArrayLength() > 0);
        Assert.DoesNotContain(AdminPassword, logsBody.RootElement.GetRawText(), StringComparison.Ordinal);

        using var settings = await admin.GetAsync(new Uri("/api/admin/settings", UriKind.Relative), Token);
        using var settingsBody = JsonDocument.Parse(await settings.Content.ReadAsStringAsync(Token));
        Assert.False(settingsBody.RootElement.GetProperty("updateChecksConfigured").GetBoolean());
        Assert.False(settingsBody.RootElement.GetProperty("watcherEnabled").GetBoolean());
        using var nothing = JsonContent.Create<object?>(null);
        using var empty = await admin.PutAsync(new Uri("/api/admin/settings", UriKind.Relative), nothing, Token);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
    }

    [Fact]
    public async Task Scan_schedule_settings_are_validated_saved_and_audited()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);

        using (var initial = JsonDocument.Parse(await admin.GetStringAsync(new Uri("/api/admin/settings", UriKind.Relative), Token)))
        {
            Assert.Equal("06:00:00", initial.RootElement.GetProperty("reconciliationDefault").GetString());
            Assert.Equal("06:00:00", initial.RootElement.GetProperty("reconciliationInterval").GetString());
        }

        foreach (var invalid in new[] { "00:05:00", "31.00:00:00", "soon" })
        {
            using var rejected = await admin.PutAsJsonAsync(new Uri("/api/admin/settings", UriKind.Relative), new { reconciliationInterval = invalid }, Token);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }

        using var saved = await admin.PutAsJsonAsync(new Uri("/api/admin/settings", UriKind.Relative), new { watcherEnabled = true, reconciliationInterval = "never" }, Token);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var body = JsonDocument.Parse(await saved.Content.ReadAsStringAsync(Token));
        Assert.True(body.RootElement.GetProperty("watcherEnabled").GetBoolean());
        Assert.Equal("never", body.RootElement.GetProperty("reconciliationInterval").GetString());

        using var daily = await admin.PutAsJsonAsync(new Uri("/api/admin/settings", UriKind.Relative), new { reconciliationInterval = "1.00:00:00" }, Token);
        using var dailyBody = JsonDocument.Parse(await daily.Content.ReadAsStringAsync(Token));
        Assert.Equal("1.00:00:00", dailyBody.RootElement.GetProperty("reconciliationInterval").GetString());
        Assert.True(dailyBody.RootElement.GetProperty("watcherEnabled").GetBoolean());

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        Assert.Equal("1.00:00:00", await db.Settings.Where(s => s.Key == ScanSchedule.IntervalKey).Select(s => s.Value).SingleAsync(Token));
        Assert.Equal(2, await db.AuditEvents.CountAsync(e => e.Type == AuditEventTypes.SettingsChanged, Token));
    }

    [Fact]
    public async Task Incoming_interval_is_validated_saved_and_applied_without_a_rescan()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books);
        using var admin = factory.CreateClient(Admin, AdminPassword);

        using (var initial = JsonDocument.Parse(await admin.GetStringAsync(new Uri("/api/admin/settings", UriKind.Relative), Token)))
        {
            Assert.Equal("00:00:30", initial.RootElement.GetProperty("incomingDefault").GetString());
            Assert.Equal("00:00:30", initial.RootElement.GetProperty("incomingInterval").GetString());
        }

        foreach (var invalid in new[] { "00:00:02", "2.00:00:00", "soon" })
        {
            using var rejected = await admin.PutAsJsonAsync(new Uri("/api/admin/settings", UriKind.Relative), new { incomingInterval = invalid }, Token);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }

        var schedule = factory.Services.GetRequiredService<ScanSchedule>();
        var scheduleChanged = false;
        TimeSpan? applied = null;
        void OnChanged(object? sender, ScanScheduleSnapshot snapshot) => scheduleChanged = true;
        void OnIncoming(object? sender, TimeSpan interval) => applied = interval;
        schedule.Changed += OnChanged;
        schedule.IncomingChanged += OnIncoming;
        try
        {
            using var saved = await admin.PutAsJsonAsync(new Uri("/api/admin/settings", UriKind.Relative), new { incomingInterval = "00:05:00" }, Token);
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            using var body = JsonDocument.Parse(await saved.Content.ReadAsStringAsync(Token));
            Assert.Equal("00:05:00", body.RootElement.GetProperty("incomingInterval").GetString());
            Assert.Equal("06:00:00", body.RootElement.GetProperty("reconciliationInterval").GetString());
        }
        finally
        {
            schedule.Changed -= OnChanged;
            schedule.IncomingChanged -= OnIncoming;
        }

        Assert.Equal(TimeSpan.FromMinutes(5), applied);
        Assert.False(scheduleChanged);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        Assert.Equal("00:05:00", await db.Settings.Where(s => s.Key == ScanSchedule.IncomingKey).Select(s => s.Value).SingleAsync(Token));
    }

    [Fact]
    public async Task Update_notice_reads_the_release_feed_and_makes_no_call_when_disabled()
    {
        using var books = new TestDirectory("opdsy-admin-");
        using var feed = new FakeFeed("""{"tag_name":"v9.1.0","html_url":"https://example.invalid/releases/9.1.0","draft":false,"prerelease":false}""");
        await using var factory = CreateServer(books, new Dictionary<string, string?>
        {
            ["Opdsy:Updates:Enabled"] = "true",
            ["Opdsy:Updates:FeedUrl"] = "https://feed.invalid/latest",
            ["Opdsy:Updates:CurrentVersion"] = "1.0.0",
            ["Opdsy:Updates:Image"] = "registry.invalid/opdsy",
        }, s => s.AddHttpClient("opdsy-updates").ConfigurePrimaryHttpMessageHandler(() => feed));
        using var admin = factory.CreateClient(Admin, AdminPassword);

        using var first = await admin.GetAsync(new Uri("/api/admin/update", UriKind.Relative), Token);
        using var cached = await admin.GetAsync(new Uri("/api/admin/update", UriKind.Relative), Token);
        using var body = JsonDocument.Parse(await first.Content.ReadAsStringAsync(Token));
        Assert.True(body.RootElement.GetProperty("updateAvailable").GetBoolean());
        Assert.Equal("9.1.0", body.RootElement.GetProperty("latestVersion").GetString());
        Assert.Equal("docker pull registry.invalid/opdsy:9.1.0", body.RootElement.GetProperty("upgradeCommand").GetString());
        Assert.Equal(1, feed.Calls);

        using var disable = await admin.PutAsJsonAsync(new Uri("/api/admin/settings", UriKind.Relative), new { updateChecks = false }, Token);
        Assert.Equal(HttpStatusCode.OK, disable.StatusCode);
        using var off = await admin.PostAsync(new Uri("/api/admin/update/check", UriKind.Relative), null, Token);
        using var offBody = JsonDocument.Parse(await off.Content.ReadAsStringAsync(Token));
        Assert.False(offBody.RootElement.GetProperty("enabled").GetBoolean());
        Assert.False(offBody.RootElement.GetProperty("updateAvailable").GetBoolean());
        Assert.Equal(1, feed.Calls);
    }

    [Fact]
    public async Task Version_notes_return_the_changelog_entry_for_the_running_version()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books, new Dictionary<string, string?>
        {
            ["Opdsy:Updates:CurrentVersion"] = "v2.10.1",
        });
        using var admin = factory.CreateClient(Admin, AdminPassword);

        using var response = await admin.GetAsync(new Uri("/api/admin/update/notes", UriKind.Relative), Token);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var notes = body.RootElement.GetProperty("notes");
        Assert.Equal("2.10.1", notes.GetProperty("version").GetString());
        Assert.Equal("2026-11-29", notes.GetProperty("date").GetString());
        Assert.Contains(notes.GetProperty("groups").EnumerateArray(), group => group.GetProperty("title").GetString() == "Added");
    }

    [Fact]
    public void Release_notes_parse_groups_and_join_wrapped_items()
    {
        using var reader = new StringReader("""
            # Changelog

            ## [Unreleased]

            ### Fixed

            - Pending.

            ## [1.2.0] - 2026-01-02

            ### Added

            - First line
              continues here.
            - Second.

            ### Fixed

            - Third.
            """);

        var entries = ReleaseNotes.Parse(reader);

        Assert.Equal(["Unreleased", "1.2.0"], entries.Select(e => e.Version));
        var release = entries[1];
        Assert.Equal("2026-01-02", release.Date);
        Assert.Equal(["Added", "Fixed"], release.Groups.Select(g => g.Title));
        Assert.Equal(["First line continues here.", "Second."], release.Groups[0].Items);
    }

    [Fact]
    public async Task Update_notice_reads_the_newest_release_tag_from_a_container_registry()
    {
        using var books = new TestDirectory("opdsy-admin-");
        using var registry = new FakeRegistry();
        await using var factory = CreateServer(books, new Dictionary<string, string?>
        {
            ["Opdsy:Updates:Enabled"] = "true",
            ["Opdsy:Updates:FeedUrl"] = "https://registry.invalid/v2/opdsy/tags/list",
            ["Opdsy:Updates:CurrentVersion"] = "2.0.12",
            ["Opdsy:Updates:Image"] = "registry.invalid/opdsy",
        }, s => s.AddHttpClient("opdsy-updates").ConfigurePrimaryHttpMessageHandler(() => registry));
        using var admin = factory.CreateClient(Admin, AdminPassword);

        using var check = await admin.PostAsync(new Uri("/api/admin/update/check", UriKind.Relative), null, Token);
        using var body = JsonDocument.Parse(await check.Content.ReadAsStringAsync(Token));

        Assert.False(body.RootElement.GetProperty("checkFailed").GetBoolean());
        Assert.Equal("2.1.3", body.RootElement.GetProperty("latestVersion").GetString());
        Assert.Equal("docker pull registry.invalid/opdsy:2.1.3", body.RootElement.GetProperty("upgradeCommand").GetString());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("releaseUrl").ValueKind);
        Assert.Equal("service=registry.invalid&scope=repository%3Aopdsy%3Apull", registry.TokenQuery);
    }

    [Fact]
    public async Task Housekeeping_removes_expired_audit_events_and_unused_files()
    {
        using var books = new TestDirectory("opdsy-admin-");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Housekeeping:AuditRetention"] = "30.00:00:00" });
        using var admin = factory.CreateClient(Admin, AdminPassword);
        var now = DateTimeOffset.UtcNow;
        int keptAuthor;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
            db.AuditEvents.AddRange(
                new AuditEvent { Type = "old.one", OccurredAt = now.AddDays(-40) },
                new AuditEvent { Type = "old.two", OccurredAt = now.AddDays(-31) },
                new AuditEvent { Type = "recent", OccurredAt = now.AddDays(-29) });
            var author = new Contributor { Name = "Pictured", PhotoMediaType = "image/jpeg" };
            db.Contributors.Add(author);
            await db.SaveChangesAsync(Token);
            keptAuthor = author.Id;
        }

        var stale = now.AddDays(-2).UtcDateTime;
        string Write(string directory, string name, DateTime? written)
        {
            var path = Path.Combine(factory.ConfigDirectory, directory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, [1]);
            if (written is { } at)
            {
                File.SetLastWriteTimeUtc(path, at);
            }

            return path;
        }

        var photo = Write("authors", $"{keptAuthor}.jpg", stale);
        var unusedPhoto = Write("authors", "9999.jpg", stale);
        var newPhoto = Write("authors", "9998.jpg", null);
        var unusedCover = Write("covers", "gone.img", stale);
        var newCover = Write("covers", "fresh.img", null);

        var result = await factory.Services.GetRequiredService<HousekeepingService>().RunOnceAsync(Token);

        using var check = factory.Services.CreateScope();
        var types = await check.ServiceProvider.GetRequiredService<OpdsyDbContext>().AuditEvents.Select(e => e.Type).ToListAsync(Token);
        Assert.Equal(new HousekeepingResult(2, 1, 1), result);
        Assert.Contains("recent", types);
        Assert.DoesNotContain("old.one", types);
        Assert.DoesNotContain("old.two", types);
        Assert.Equal([true, false, true, false, true], new[] { photo, unusedPhoto, newPhoto, unusedCover, newCover }.Select(File.Exists));
    }

    [Fact]
    public async Task Update_checks_disabled_in_configuration_never_call_out()
    {
        using var books = new TestDirectory("opdsy-admin-");
        using var feed = new FakeFeed("{}");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Updates:Enabled"] = "false" },
            s => s.AddHttpClient("opdsy-updates").ConfigurePrimaryHttpMessageHandler(() => feed));
        using var admin = factory.CreateClient(Admin, AdminPassword);

        using var enable = await admin.PutAsJsonAsync(new Uri("/api/admin/settings", UriKind.Relative), new { updateChecks = true }, Token);
        using var check = await admin.PostAsync(new Uri("/api/admin/update/check", UriKind.Relative), null, Token);
        using var body = JsonDocument.Parse(await check.Content.ReadAsStringAsync(Token));

        Assert.False(body.RootElement.GetProperty("enabled").GetBoolean());
        Assert.False(body.RootElement.GetProperty("configurationAllows").GetBoolean());
        Assert.Equal(0, feed.Calls);
    }

    [Fact]
    public async Task A_failing_release_feed_is_reported_without_breaking_the_page()
    {
        using var books = new TestDirectory("opdsy-admin-");
        using var feed = new FakeFeed("not json");
        await using var factory = CreateServer(books, new Dictionary<string, string?> { ["Opdsy:Updates:Enabled"] = "true", ["Opdsy:Updates:FeedUrl"] = "https://feed.invalid/latest" },
            s => s.AddHttpClient("opdsy-updates").ConfigurePrimaryHttpMessageHandler(() => feed));
        using var admin = factory.CreateClient(Admin, AdminPassword);

        using var check = await admin.PostAsync(new Uri("/api/admin/update/check", UriKind.Relative), null, Token);
        using var body = JsonDocument.Parse(await check.Content.ReadAsStringAsync(Token));

        Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        Assert.True(body.RootElement.GetProperty("checkFailed").GetBoolean());
    }

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static OpdsyServerFactory CreateServer(TestDirectory books, IDictionary<string, string?>? extra = null, Action<IServiceCollection>? services = null)
    {
        Directory.CreateDirectory(books.Combine("library"));
        new EpubBuilder { Title = "Existing" }.WriteTo(books.Combine("library", "existing.epub"));
        var settings = new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = Admin,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Opdsy:BooksDirectory"] = books.Path,
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Libraries:0:Name"] = "Books",
            ["Opdsy:Libraries:0:Path"] = "library",
        };
        foreach (var (key, value) in extra ?? new Dictionary<string, string?>())
        {
            settings[key] = value;
        }

        return new OpdsyServerFactory(settings, configureServices: services);
    }

    private static async Task<int> WaitForLibraryAsync(HttpClient client)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            using var response = await client.GetAsync(new Uri("/api/admin/libraries", UriKind.Relative), Token);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
                var library = body.RootElement[0];
                if (library.GetProperty("counts").GetProperty("publications").GetInt32() == 1 && !library.GetProperty("scanning").GetBoolean())
                {
                    return library.GetProperty("id").GetInt32();
                }
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The library was not scanned in time.");
    }

    private sealed class FakeRegistry : HttpMessageHandler
    {
        public string? TokenQuery { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/token")
            {
                TokenQuery = request.RequestUri.Query.TrimStart('?');
                return Task.FromResult(Json("""{"token":"anonymous"}"""));
            }

            if (request.Headers.Authorization is not { Scheme: "Bearer", Parameter: "anonymous" })
            {
                var challenge = new HttpResponseMessage(HttpStatusCode.Unauthorized);
                challenge.Headers.WwwAuthenticate.ParseAdd("""Bearer realm="https://registry.invalid/token",service="registry.invalid",scope="repository:opdsy:pull" """.Trim());
                return Task.FromResult(challenge);
            }

            return Task.FromResult(Json("""{"name":"opdsy","tags":["latest","sha-abc1234","2.0.12","2.1.3","2.1.10-beta","v2.1.2","nas-test","3.0"]}"""));
        }

        private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    private sealed class FakeFeed(string body) : HttpMessageHandler
    {
        private int calls;

        public int Calls => Volatile.Read(ref calls);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
