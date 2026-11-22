using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Opdsy.Server.Auth.Tests;

public sealed class AdminApiTests
{
    private static readonly int[] UnknownIds = [999];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Administrators_can_create_and_list_users_without_exposing_hashes()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);

        using var created = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName = "carol", password = "carol's long secret" }, Token);
        using var duplicate = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName = "CAROL", password = "carol's long secret" }, Token);
        using var badRole = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName = "dave", password = "dave's long secret", role = "owner" }, Token);
        using var weak = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName = "erin", password = "weak" }, Token);
        using var secondAdmin = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName = "frank", password = "frank's long secret", role = "admin" }, Token);
        using var list = await admin.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        var body = await list.Content.ReadAsStringAsync(Token);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badRole.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal(HttpStatusCode.Created, secondAdmin.StatusCode);
        Assert.Contains("\"userName\":\"carol\",\"role\":\"reader\"", body, StringComparison.Ordinal);
        Assert.Contains("\"userName\":\"frank\",\"role\":\"admin\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("hash", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AQAAAA", body, StringComparison.Ordinal);
        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.UserCreated)));
    }

    [Fact]
    public async Task App_passwords_authenticate_until_revoked_while_the_main_password_keeps_working()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        var readerId = await ReaderIdAsync(host);

        using var created = await admin.PostAsJsonAsync(new Uri($"/api/admin/users/{readerId}/app-passwords", UriKind.Relative), new { name = "Kobo" }, Token);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.True(created.Headers.CacheControl?.NoStore);
        using var json = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Token));
        var token = json.RootElement.GetProperty("password").GetString()!;
        var appPasswordId = json.RootElement.GetProperty("appPassword").GetProperty("id").GetInt32();
        Assert.Equal(32, token.Length);
        Assert.Null(await host.WithDbAsync(db => db.AppPasswords.Where(a => a.PasswordHash == token).Select(a => (int?)a.Id).SingleOrDefaultAsync()));

        using var device = host.CreateClient(AuthTestHost.ReaderName, token);
        using var main = host.CreateClient(AuthTestHost.ReaderName, AuthTestHost.ReaderPassword);
        using var wrongUser = host.CreateClient(AuthTestHost.AdminName, token);
        Assert.Equal(HttpStatusCode.OK, (await device.GetAsync(new Uri("/protected", UriKind.Relative), Token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await device.GetAsync(new Uri("/protected", UriKind.Relative), Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await wrongUser.GetAsync(new Uri("/protected", UriKind.Relative), Token)).StatusCode);
        Assert.NotNull(await host.WithDbAsync(db => db.AppPasswords.Where(a => a.Id == appPasswordId).Select(a => a.LastUsedAt).SingleAsync()));

        using var listed = await admin.GetAsync(new Uri($"/api/admin/users/{readerId}/app-passwords", UriKind.Relative), Token);
        var listBody = await listed.Content.ReadAsStringAsync(Token);
        Assert.Contains("\"name\":\"Kobo\"", listBody, StringComparison.Ordinal);
        Assert.DoesNotContain(token, listBody, StringComparison.Ordinal);
        Assert.DoesNotContain("hash", listBody, StringComparison.OrdinalIgnoreCase);

        using var revoked = await admin.DeleteAsync(new Uri($"/api/admin/users/{readerId}/app-passwords/{appPasswordId}", UriKind.Relative), Token);
        using var revokedAgain = await admin.DeleteAsync(new Uri($"/api/admin/users/{readerId}/app-passwords/{appPasswordId}", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, revokedAgain.StatusCode);

        using var afterRevoke = await device.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        await AuthenticationTests.AssertChallengeAsync(afterRevoke);
        Assert.Equal(HttpStatusCode.OK, (await main.GetAsync(new Uri("/protected", UriKind.Relative), Token)).StatusCode);
        Assert.Equal(1, await host.WithDbAsync(db => db.AuditEvents.CountAsync(e => e.Type == AuditEventTypes.AppPasswordRevoked)));
        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.AppPasswordCreated)));
    }

    [Fact]
    public async Task App_password_requests_are_validated()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        var readerId = await ReaderIdAsync(host);

        using var unnamed = await admin.PostAsJsonAsync(new Uri($"/api/admin/users/{readerId}/app-passwords", UriKind.Relative), new { name = " " }, Token);
        using var missingUser = await admin.PostAsJsonAsync(new Uri("/api/admin/users/999/app-passwords", UriKind.Relative), new { name = "Kobo" }, Token);
        using var missingList = await admin.GetAsync(new Uri("/api/admin/users/999/app-passwords", UriKind.Relative), Token);
        using var missingRevoke = await admin.DeleteAsync(new Uri($"/api/admin/users/{readerId}/app-passwords/999", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.BadRequest, unnamed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingUser.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingList.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingRevoke.StatusCode);
    }

    [Fact]
    public async Task Active_app_passwords_are_limited_per_user()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        var readerId = await ReaderIdAsync(host);

        for (var i = 0; i < 25; i++)
        {
            using var ok = await admin.PostAsJsonAsync(new Uri($"/api/admin/users/{readerId}/app-passwords", UriKind.Relative), new { name = "Device" }, Token);
            Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        }

        using var tooMany = await admin.PostAsJsonAsync(new Uri($"/api/admin/users/{readerId}/app-passwords", UriKind.Relative), new { name = "One more" }, Token);
        Assert.Equal(HttpStatusCode.Conflict, tooMany.StatusCode);
    }

    [Fact]
    public async Task Main_password_shaped_like_an_app_password_still_works()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        var password = new string('z', 32);
        using var created = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName = "long", password }, Token);
        using var client = host.CreateClient("long", password);
        using var wrong = host.CreateClient("long", new string('y', 32));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/protected", UriKind.Relative), Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await wrong.GetAsync(new Uri("/protected", UriKind.Relative), Token)).StatusCode);
    }

    [Fact]
    public async Task Library_access_can_be_read_and_updated()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        var libraryId = await host.AddLibraryAsync("Private");
        var readerId = await ReaderIdAsync(host);

        using var updated = await admin.PutAsJsonAsync(new Uri($"/api/admin/libraries/{libraryId}/access", UriKind.Relative), new { restricted = true, allowAnonymous = false, userIds = new[] { readerId, readerId } }, Token);
        using var read = await admin.GetAsync(new Uri($"/api/admin/libraries/{libraryId}/access", UriKind.Relative), Token);
        using var unknownUser = await admin.PutAsJsonAsync(new Uri($"/api/admin/libraries/{libraryId}/access", UriKind.Relative), new { restricted = true, allowAnonymous = false, userIds = UnknownIds }, Token);
        using var missing = await admin.GetAsync(new Uri("/api/admin/libraries/999/access", UriKind.Relative), Token);
        using var missingPut = await admin.PutAsJsonAsync(new Uri("/api/admin/libraries/999/access", UriKind.Relative), new { restricted = true, allowAnonymous = false }, Token);
        using var nullBody = new StringContent("null", System.Text.Encoding.UTF8, "application/json");
        using var empty = await admin.PutAsync(new Uri($"/api/admin/libraries/{libraryId}/access", UriKind.Relative), nullBody, Token);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal($"{{\"libraryId\":{libraryId},\"name\":\"Private\",\"restricted\":true,\"allowAnonymous\":false,\"userIds\":[{readerId}]}}", await read.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.BadRequest, unknownUser.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingPut.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.LibraryAccessChanged)));
    }

    [Fact]
    public async Task Audit_endpoint_returns_recent_events_newest_first()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        using var wrong = host.CreateClient(AuthTestHost.ReaderName, "the wrong password");
        using var failed = await wrong.GetAsync(new Uri("/protected", UriKind.Relative), Token);

        using var response = await admin.GetAsync(new Uri("/api/admin/audit?limit=2", UriKind.Relative), Token);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        using var clamped = await admin.GetAsync(new Uri("/api/admin/audit?limit=0", UriKind.Relative), Token);
        using var clampedJson = JsonDocument.Parse(await clamped.Content.ReadAsStringAsync(Token));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, json.RootElement.GetArrayLength());
        Assert.Equal(AuditEventTypes.AuthenticationSucceeded, json.RootElement[0].GetProperty("type").GetString());
        Assert.Equal(AuditEventTypes.AuthenticationFailed, json.RootElement[1].GetProperty("type").GetString());
        Assert.Equal(1, clampedJson.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task Catalogue_access_follows_role_grant_and_anonymous_rules()
    {
        await using var host = await AuthTestHost.StartAsync();
        var open = await host.AddLibraryAsync("Open");
        var restricted = await host.AddLibraryAsync("Restricted", restricted: true);
        var granted = await host.AddLibraryAsync("Granted", restricted: true);
        var readerId = await ReaderIdAsync(host);
        await host.WithDbAsync(async db =>
        {
            db.LibraryUserAccess.Add(new Data.Entities.LibraryUserAccess { LibraryId = granted, UserId = readerId });
            return await db.SaveChangesAsync();
        });
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        using var reader = host.CreateClient(AuthTestHost.ReaderName, AuthTestHost.ReaderPassword);
        using var anonymous = host.CreateClient();
        using var wrong = host.CreateClient(AuthTestHost.ReaderName, "the wrong password");

        Assert.Equal($"{{\"isAnonymous\":false,\"libraryIds\":[{open},{restricted},{granted}]}}", await BodyAsync(admin, "/catalogue"));
        Assert.Equal($"{{\"isAnonymous\":false,\"libraryIds\":[{open},{granted}]}}", await BodyAsync(reader, "/catalogue"));
        using (var challenged = await anonymous.GetAsync(new Uri("/catalogue", UriKind.Relative), Token))
        {
            await AuthenticationTests.AssertChallengeAsync(challenged);
        }

        await host.WithDbAsync(db => db.Libraries.Where(l => l.Id == restricted).ExecuteUpdateAsync(s => s.SetProperty(l => l.AllowAnonymous, true)));
        Assert.Equal($"{{\"isAnonymous\":true,\"libraryIds\":[{restricted}]}}", await BodyAsync(anonymous, "/catalogue"));
        Assert.Equal($"{{\"isAnonymous\":false,\"libraryIds\":[{open},{restricted},{granted}]}}", await BodyAsync(reader, "/catalogue"));
        using var failed = await wrong.GetAsync(new Uri("/catalogue", UriKind.Relative), Token);
        await AuthenticationTests.AssertChallengeAsync(failed);
    }

    [Fact]
    public async Task Limited_users_only_see_the_libraries_granted_to_them()
    {
        await using var host = await AuthTestHost.StartAsync();
        var open = await host.AddLibraryAsync("Open");
        var shared = await host.AddLibraryAsync("Shared", restricted: true);
        var kids = await host.AddLibraryAsync("Kids");
        await host.WithDbAsync(db => db.Libraries.Where(l => l.Id == shared).ExecuteUpdateAsync(s => s.SetProperty(l => l.AllowAnonymous, true)));
        var readerId = await ReaderIdAsync(host);
        var adminId = await host.WithDbAsync(db => db.Users.Where(u => u.UserName == AuthTestHost.AdminName).Select(u => u.Id).SingleAsync());
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        using var reader = host.CreateClient(AuthTestHost.ReaderName, AuthTestHost.ReaderPassword);
        var path = new Uri($"/api/admin/users/{readerId}/library-access", UriKind.Relative);

        using var limited = await admin.PutAsJsonAsync(path, new { limited = true, libraryIds = new[] { kids } }, Token);
        Assert.Equal(HttpStatusCode.OK, limited.StatusCode);
        Assert.Equal($"{{\"isAnonymous\":false,\"libraryIds\":[{kids}]}}", await BodyAsync(reader, "/catalogue"));
        using (var json = JsonDocument.Parse(await BodyAsync(admin, path.OriginalString)))
        {
            Assert.True(json.RootElement.GetProperty("limited").GetBoolean());
            var access = json.RootElement.GetProperty("libraries").EnumerateArray()
                .ToDictionary(l => l.GetProperty("libraryId").GetInt32(), l => l.GetProperty("hasAccess").GetBoolean());
            Assert.Equal(new Dictionary<int, bool> { [kids] = true, [open] = false, [shared] = false }, access);
        }

        using var unlimited = await admin.PutAsJsonAsync(path, new { limited = false, libraryIds = Array.Empty<int>() }, Token);
        Assert.Equal(HttpStatusCode.OK, unlimited.StatusCode);
        Assert.Equal($"{{\"isAnonymous\":false,\"libraryIds\":[{open},{shared},{kids}]}}", await BodyAsync(reader, "/catalogue"));

        using var adminLimited = await admin.PutAsJsonAsync(new Uri($"/api/admin/users/{adminId}/library-access", UriKind.Relative), new { limited = true, libraryIds = new[] { kids } }, Token);
        using var unknownLibrary = await admin.PutAsJsonAsync(path, new { limited = true, libraryIds = UnknownIds }, Token);
        using var missing = await admin.GetAsync(new Uri("/api/admin/users/999/library-access", UriKind.Relative), Token);
        using var forbidden = await reader.GetAsync(path, Token);
        Assert.Equal(HttpStatusCode.BadRequest, adminLimited.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknownLibrary.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.UserLibraryAccessChanged)));
    }

    [Fact]
    public async Task Avatars_must_be_a_preset_and_can_be_cleared()
    {
        await using var host = await AuthTestHost.StartAsync();
        var readerId = await ReaderIdAsync(host);
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        var path = new Uri($"/api/admin/users/{readerId}", UriKind.Relative);

        using var chosen = await admin.PutAsJsonAsync(path, new { role = "reader", disabled = false, avatar = "fox" }, Token);
        using var unknown = await admin.PutAsJsonAsync(path, new { role = "reader", disabled = false, avatar = "../evil.svg" }, Token);
        using var untouched = await admin.PutAsJsonAsync(path, new { role = "reader", disabled = false }, Token);

        Assert.Equal(HttpStatusCode.OK, chosen.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        using var kept = JsonDocument.Parse(await untouched.Content.ReadAsStringAsync(Token));
        Assert.Equal("fox", kept.RootElement.GetProperty("avatar").GetString());

        using var cleared = await admin.PutAsJsonAsync(path, new { role = "reader", disabled = false, avatar = "" }, Token);
        using var reset = JsonDocument.Parse(await cleared.Content.ReadAsStringAsync(Token));
        Assert.Equal(JsonValueKind.Null, reset.RootElement.GetProperty("avatar").ValueKind);
    }

    private static async Task<string> BodyAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Token);
    }

    private static Task<int> ReaderIdAsync(AuthTestHost host) =>
        host.WithDbAsync(db => db.Users.Where(u => u.UserName == AuthTestHost.ReaderName).Select(u => u.Id).SingleAsync());
}
