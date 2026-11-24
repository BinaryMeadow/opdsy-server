using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Auth.Tests;

public sealed class SessionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Administrators_sign_in_with_a_strict_http_only_cookie_and_sign_out()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient();

        using var before = await client.GetAsync(new Uri("/api/session", UriKind.Relative), Token);
        using var beforeBody = JsonDocument.Parse(await before.Content.ReadAsStringAsync(Token));
        Assert.False(beforeBody.RootElement.GetProperty("authenticated").GetBoolean());

        using var signIn = await client.PostAsJsonAsync(new Uri("/api/session", UriKind.Relative), new { userName = AuthTestHost.AdminName, password = AuthTestHost.AdminPassword }, Token);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        var cookie = Assert.Single(signIn.Headers.GetValues("Set-Cookie"), c => c.StartsWith(AuthConstants.SessionCookieName + "=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);

        using var users = await client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.OK, users.StatusCode);
        using var after = await client.GetAsync(new Uri("/api/session", UriKind.Relative), Token);
        using var afterBody = JsonDocument.Parse(await after.Content.ReadAsStringAsync(Token));
        Assert.True(afterBody.RootElement.GetProperty("authenticated").GetBoolean());
        Assert.Equal(AuthTestHost.AdminName, afterBody.RootElement.GetProperty("userName").GetString());

        using var opds = await client.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.Unauthorized, opds.StatusCode);

        using var signOut = await client.DeleteAsync(new Uri("/api/session", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.NoContent, signOut.StatusCode);
        using var denied = await client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.SessionStarted)));
        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.SessionEnded)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Remember_me_keeps_the_session_cookie_across_browser_restarts(bool remember)
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient();

        using var signIn = await client.PostAsJsonAsync(new Uri("/api/session", UriKind.Relative), new { userName = AuthTestHost.AdminName, password = AuthTestHost.AdminPassword, rememberMe = remember }, Token);

        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        var cookie = Assert.Single(signIn.Headers.GetValues("Set-Cookie"), c => c.StartsWith(AuthConstants.SessionCookieName + "=", StringComparison.Ordinal));
        var expires = cookie.Split(';').Select(p => p.Trim()).FirstOrDefault(p => p.StartsWith("expires=", StringComparison.OrdinalIgnoreCase));
        if (!remember)
        {
            Assert.Null(expires);
            return;
        }

        Assert.NotNull(expires);
        var at = DateTimeOffset.Parse(expires["expires=".Length..], System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(at, DateTimeOffset.UtcNow.AddDays(29), DateTimeOffset.UtcNow.AddDays(31));
    }

    [Fact]
    public async Task Readers_sign_in_to_the_web_library_but_cannot_use_the_admin_api()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient();

        using var signIn = await client.PostAsJsonAsync(new Uri("/api/session", UriKind.Relative), new { userName = AuthTestHost.ReaderName, password = AuthTestHost.ReaderPassword }, Token);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        using var status = await client.GetAsync(new Uri("/api/session", UriKind.Relative), Token);
        using var body = JsonDocument.Parse(await status.Content.ReadAsStringAsync(Token));
        Assert.True(body.RootElement.GetProperty("authenticated").GetBoolean());
        Assert.Equal("reader", body.RootElement.GetProperty("role").GetString());
        Assert.True(body.RootElement.GetProperty("webLibrary").GetBoolean());

        using var users = await client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.Forbidden, users.StatusCode);
    }

    [Fact]
    public async Task Readers_cannot_start_a_session_when_the_web_library_is_turned_off()
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?> { ["Opdsy:WebLibrary:Enabled"] = "false" });
        using var client = host.CreateClient();

        using var reader = await client.PostAsJsonAsync(new Uri("/api/session", UriKind.Relative), new { userName = AuthTestHost.ReaderName, password = AuthTestHost.ReaderPassword }, Token);
        Assert.Equal(HttpStatusCode.Forbidden, reader.StatusCode);
        Assert.Contains("Web library", await reader.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        using var admin = await client.PostAsJsonAsync(new Uri("/api/session", UriKind.Relative), new { userName = AuthTestHost.AdminName, password = AuthTestHost.AdminPassword }, Token);
        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
    }

    [Fact]
    public async Task Wrong_passwords_and_app_passwords_cannot_start_a_session()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        var adminId = await host.WithDbAsync(db => db.Users.Where(u => u.UserName == AuthTestHost.AdminName).Select(u => u.Id).SingleAsync());
        using var created = await admin.PostAsJsonAsync(new Uri($"/api/admin/users/{adminId}/app-passwords", UriKind.Relative), new { name = "Script" }, Token);
        using var json = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Token));
        var appPassword = json.RootElement.GetProperty("password").GetString()!;
        using var client = host.CreateClient();

        foreach (var (user, password) in new[] { (AuthTestHost.ReaderName, "not the password"), (AuthTestHost.AdminName, "not the password"), (AuthTestHost.AdminName, appPassword) })
        {
            using var response = await client.PostAsJsonAsync(new Uri("/api/session", UriKind.Relative), new { userName = user, password }, Token);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.False(response.Headers.Contains("Set-Cookie") && response.Headers.GetValues("Set-Cookie").Any(c => c.StartsWith(AuthConstants.SessionCookieName + "=", StringComparison.Ordinal)));
        }

        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.SessionRefused)));
    }

    [Fact]
    public async Task Readers_without_a_password_sign_in_only_from_the_local_network()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        using var created = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName = "kid" }, Token);
        using var adminWithout = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName = "boss", role = "admin" }, Token);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, adminWithout.StatusCode);
        using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Token));
        Assert.False(createdBody.RootElement.GetProperty("hasPassword").GetBoolean());
        var kidId = createdBody.RootElement.GetProperty("id").GetInt32();

        Assert.Equal(HttpStatusCode.OK, await SignInFromAsync(host, "kid", "192.168.1.20"));
        Assert.Equal(HttpStatusCode.Unauthorized, await SignInFromAsync(host, "kid", "203.0.113.5"));
        Assert.Equal(HttpStatusCode.Unauthorized, await SignInFromAsync(host, "kid", "192.168.1.20", forwardedFor: "203.0.113.5"));
        Assert.Equal(HttpStatusCode.Unauthorized, await SignInFromAsync(host, AuthTestHost.ReaderName, "192.168.1.20"));
        Assert.Equal(HttpStatusCode.OK, await BasicFromAsync(host, "kid", "192.168.1.20"));
        Assert.Equal(HttpStatusCode.Unauthorized, await BasicFromAsync(host, "kid", "203.0.113.5"));

        using var promote = await admin.PutAsJsonAsync(new Uri($"/api/admin/users/{kidId}", UriKind.Relative), new { role = "admin" }, Token);
        using var setPassword = await admin.PutAsJsonAsync(new Uri($"/api/admin/users/{kidId}/password", UriKind.Relative), new { password = "a long kid password" }, Token);
        Assert.Equal(HttpStatusCode.BadRequest, promote.StatusCode);
        Assert.Equal(HttpStatusCode.OK, setPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await SignInFromAsync(host, "kid", "192.168.1.20"));

        var adminId = await host.WithDbAsync(db => db.Users.Where(u => u.UserName == AuthTestHost.AdminName).Select(u => u.Id).SingleAsync());
        using var removeAdmin = await admin.DeleteAsync(new Uri($"/api/admin/users/{adminId}/password", UriKind.Relative), Token);
        using var remove = await admin.DeleteAsync(new Uri($"/api/admin/users/{kidId}/password", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.BadRequest, removeAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, remove.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await SignInFromAsync(host, "kid", "192.168.1.20"));
    }

    private static async Task<HttpStatusCode> SignInFromAsync(AuthTestHost host, string userName, string address, string? forwardedFor = null)
    {
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/session", UriKind.Relative)) { Content = JsonContent.Create(new { userName, password = "" }) };
        request.Headers.Add(AuthTestHost.RemoteAddressHeader, address);
        if (forwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }

        using var response = await client.SendAsync(request, Token);
        return response.StatusCode;
    }

    private static async Task<HttpStatusCode> BasicFromAsync(AuthTestHost host, string userName, string address)
    {
        using var client = host.CreateClient(userName, "");
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/protected", UriKind.Relative));
        request.Headers.Add(AuthTestHost.RemoteAddressHeader, address);
        using var response = await client.SendAsync(request, Token);
        return response.StatusCode;
    }

    [Fact]
    public async Task State_changing_requests_without_an_antiforgery_token_are_rejected()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);

        using var missing = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/admin/users", UriKind.Relative))
        {
            Content = JsonContent.Create(new { userName = "carol", password = "carol's long secret" }),
        };
        missing.Headers.Add(AntiforgeryHandler.SkipHeader, "1");
        using var forged = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/admin/users", UriKind.Relative))
        {
            Content = JsonContent.Create(new { userName = "carol", password = "carol's long secret" }),
        };
        forged.Headers.Add(AntiforgeryHandler.TokenHeader, "forged");
        using var signIn = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/session", UriKind.Relative))
        {
            Content = JsonContent.Create(new { userName = AuthTestHost.AdminName, password = AuthTestHost.AdminPassword }),
        };
        signIn.Headers.Add(AntiforgeryHandler.SkipHeader, "1");

        using var missingResponse = await admin.SendAsync(missing, Token);
        using var forgedResponse = await admin.SendAsync(forged, Token);
        using var anonymous = host.CreateClient();
        using var signInResponse = await anonymous.SendAsync(signIn, Token);
        using var withToken = await admin.PostAsJsonAsync(new Uri("/api/admin/users", UriKind.Relative), new { userName = "carol", password = "carol's long secret" }, Token);

        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);
        Assert.Equal("application/problem+json", missingResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.BadRequest, forgedResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, signInResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, withToken.StatusCode);
        Assert.Contains(host.Logs.Messages, m => m.Contains("without a valid antiforgery token", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Antiforgery_token_endpoint_is_not_cacheable_and_requires_a_secure_transport()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var secure = host.CreateClient();
        using var insecure = host.CreateClient(https: false);

        using var token = await secure.GetAsync(new Uri("/api/antiforgery", UriKind.Relative), Token);
        using var refused = await insecure.GetAsync(new Uri("/api/antiforgery", UriKind.Relative), Token);
        using var body = JsonDocument.Parse(await token.Content.ReadAsStringAsync(Token));

        Assert.Equal(HttpStatusCode.OK, token.StatusCode);
        Assert.True(token.Headers.CacheControl?.NoStore);
        Assert.Equal(AuthConstants.AntiforgeryHeaderName, body.RootElement.GetProperty("headerName").GetString());
        Assert.False(string.IsNullOrEmpty(body.RootElement.GetProperty("token").GetString()));
        Assert.NotEqual(HttpStatusCode.OK, refused.StatusCode);
    }

    [Fact]
    public async Task Changing_a_password_ends_existing_sessions()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient();
        using (var signIn = await client.PostAsJsonAsync(new Uri("/api/session", UriKind.Relative), new { userName = AuthTestHost.AdminName, password = AuthTestHost.AdminPassword }, Token))
        {
            Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        }

        var adminId = await host.WithDbAsync(db => db.Users.Where(u => u.UserName == AuthTestHost.AdminName).Select(u => u.Id).SingleAsync());
        using var changed = await client.PutAsJsonAsync(new Uri($"/api/admin/users/{adminId}/password", UriKind.Relative), new { password = "a brand new admin secret" }, Token);
        using var after = await client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task Administrators_can_update_and_delete_users_but_never_remove_the_last_administrator()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        var adminId = await host.WithDbAsync(db => db.Users.Where(u => u.UserName == AuthTestHost.AdminName).Select(u => u.Id).SingleAsync());
        var readerId = await host.WithDbAsync(db => db.Users.Where(u => u.UserName == AuthTestHost.ReaderName).Select(u => u.Id).SingleAsync());

        using var demoteSelf = await admin.PutAsJsonAsync(new Uri($"/api/admin/users/{adminId}", UriKind.Relative), new { role = "reader" }, Token);
        using var disableSelf = await admin.PutAsJsonAsync(new Uri($"/api/admin/users/{adminId}", UriKind.Relative), new { disabled = true }, Token);
        using var deleteSelf = await admin.DeleteAsync(new Uri($"/api/admin/users/{adminId}", UriKind.Relative), Token);
        using var badRole = await admin.PutAsJsonAsync(new Uri($"/api/admin/users/{readerId}", UriKind.Relative), new { role = "owner" }, Token);
        using var missing = await admin.PutAsJsonAsync(new Uri("/api/admin/users/9999", UriKind.Relative), new { disabled = true }, Token);
        using var weak = await admin.PutAsJsonAsync(new Uri($"/api/admin/users/{readerId}/password", UriKind.Relative), new { password = "weak" }, Token);
        using var disable = await admin.PutAsJsonAsync(new Uri($"/api/admin/users/{readerId}", UriKind.Relative), new { disabled = true }, Token);
        using var promote = await admin.PutAsJsonAsync(new Uri($"/api/admin/users/{readerId}", UriKind.Relative), new { role = "admin", disabled = false }, Token);
        using var reset = await admin.PutAsJsonAsync(new Uri($"/api/admin/users/{readerId}/password", UriKind.Relative), new { password = "a new reader secret" }, Token);

        Assert.Equal(HttpStatusCode.BadRequest, demoteSelf.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, disableSelf.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, deleteSelf.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badRole.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal(HttpStatusCode.OK, disable.StatusCode);
        Assert.Equal(HttpStatusCode.OK, promote.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.True(await host.WithDbAsync(db => db.Users.Where(u => u.Id == readerId).Select(u => u.IsAdmin).SingleAsync()));

        using var reader = host.CreateClient(AuthTestHost.ReaderName, "a new reader secret");
        using var demoteOther = await reader.PutAsJsonAsync(new Uri($"/api/admin/users/{adminId}", UriKind.Relative), new { role = "reader" }, Token);
        Assert.Equal(HttpStatusCode.OK, demoteOther.StatusCode);
        using var demoteSelfLast = await reader.PutAsJsonAsync(new Uri($"/api/admin/users/{readerId}", UriKind.Relative), new { role = "reader" }, Token);
        Assert.Equal(HttpStatusCode.BadRequest, demoteSelfLast.StatusCode);

        using var deleted = await reader.DeleteAsync(new Uri($"/api/admin/users/{adminId}", UriKind.Relative), Token);
        using var deletedAgain = await reader.DeleteAsync(new Uri($"/api/admin/users/{adminId}", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deletedAgain.StatusCode);
        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.UserDeleted)));
        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.UserUpdated)));
        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.UserPasswordChanged)));
    }
}
