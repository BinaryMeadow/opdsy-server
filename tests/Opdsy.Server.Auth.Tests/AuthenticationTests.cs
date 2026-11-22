using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Opdsy.Server.Auth.Tests;

public sealed class AuthenticationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Missing_credentials_get_the_authentication_document_challenge()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient();

        using var response = await client.GetAsync(new Uri("/protected", UriKind.Relative), Token);

        await AssertChallengeAsync(response);
    }

    [Fact]
    public async Task Authentication_document_is_served_anonymously()
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?>());
        using var client = host.CreateClient();

        using var response = await client.GetAsync(new Uri("/opds/auth", UriKind.Relative), Token);
        using var headRequest = new HttpRequestMessage(HttpMethod.Head, new Uri("/opds/auth", UriKind.Relative));
        using var head = await client.SendAsync(headRequest, Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Equal("application/opds-authentication+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.Equal("https://localhost/opds/auth", document.RootElement.GetProperty("id").GetString());
        Assert.Equal("OPDSy Server", document.RootElement.GetProperty("title").GetString());
        var method = document.RootElement.GetProperty("authentication")[0];
        Assert.Equal("http://opds-spec.org/auth/basic", method.GetProperty("type").GetString());
        Assert.True(method.GetProperty("labels").TryGetProperty("login", out _));
        Assert.True(method.GetProperty("labels").TryGetProperty("password", out _));
    }

    [Fact]
    public async Task Valid_credentials_authenticate_with_role_claims()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);

        using var first = await client.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        using var cached = await client.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        using var upper = host.CreateClient("ADMIN", AuthTestHost.AdminPassword);
        using var caseInsensitive = await upper.GetAsync(new Uri("/protected", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("admin", await first.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, cached.StatusCode);
        Assert.Equal(HttpStatusCode.OK, caseInsensitive.StatusCode);
        var successes = await host.WithDbAsync(db => db.AuditEvents.CountAsync(e => e.Type == AuditEventTypes.AuthenticationSucceeded));
        Assert.Equal(1, successes);
    }

    [Theory]
    [InlineData("admin", "wrong password!")]
    [InlineData("nobody", "administrator secret")]
    [InlineData("admin", "Administrator secret")]
    public async Task Wrong_credentials_are_challenged_and_audited(string userName, string password)
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient(userName, password);

        using var response = await client.GetAsync(new Uri("/protected", UriKind.Relative), Token);

        await AssertChallengeAsync(response);
        var failure = await host.WithDbAsync(db => db.AuditEvents.SingleAsync(e => e.Type == AuditEventTypes.AuthenticationFailed));
        Assert.DoesNotContain(password, failure.Detail ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Basic")]
    [InlineData("Basic !!!!")]
    [InlineData("Basic YWRtaW4=")]
    public async Task Malformed_basic_headers_are_challenged(string header)
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/protected", UriKind.Relative));
        request.Headers.TryAddWithoutValidation("Authorization", header);

        using var response = await client.SendAsync(request, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Other_authorization_schemes_are_ignored()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "token");

        using var response = await client.GetAsync(new Uri("/protected", UriKind.Relative), Token);

        await AssertChallengeAsync(response);
    }

    [Fact]
    public async Task Disabled_users_cannot_authenticate()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient(AuthTestHost.ReaderName, AuthTestHost.ReaderPassword);
        using var before = await client.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        await host.WithDbAsync(db => db.Users.Where(u => u.UserName == AuthTestHost.ReaderName).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsDisabled, true)));

        using var after = await client.GetAsync(new Uri("/protected", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Detail == "Account disabled.")));
    }

    [Fact]
    public async Task Changing_the_stored_hash_invalidates_cached_credentials()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient(AuthTestHost.ReaderName, AuthTestHost.ReaderPassword);
        using var before = await client.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        await host.WithDbAsync(db => db.Users.Where(u => u.UserName == AuthTestHost.ReaderName).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, "AQAAAAIAAYagAAAAEInvalidHashValue==")));

        using var after = await client.GetAsync(new Uri("/protected", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task Repeated_failures_lock_the_account_until_the_lockout_expires()
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?>
        {
            ["Opdsy:Security:AccountFailureLimit"] = "3",
            ["Opdsy:Security:LockoutMinutes"] = "5",
        });
        using var wrong = host.CreateClient(AuthTestHost.ReaderName, "not the password");
        using var right = host.CreateClient(AuthTestHost.ReaderName, AuthTestHost.ReaderPassword);

        for (var i = 0; i < 3; i++)
        {
            using var failed = await wrong.GetAsync(new Uri("/protected", UriKind.Relative), Token);
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var locked = await right.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        Assert.Equal((HttpStatusCode)429, locked.StatusCode);
        Assert.Equal("application/problem+json", locked.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TimeSpan.FromMinutes(5), locked.Headers.RetryAfter?.Delta);
        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.AuthenticationLockedOut)));

        using var otherUser = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        using var unaffected = await otherUser.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.OK, unaffected.StatusCode);

        host.Time.Advance(TimeSpan.FromMinutes(5));
        using var unlocked = await right.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
    }

    [Fact]
    public async Task Repeated_failures_from_one_address_lock_that_address()
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?>
        {
            ["Opdsy:Security:AddressFailureLimit"] = "2",
        });
        using var client = host.CreateClient();

        foreach (var user in new[] { "one", "two" })
        {
            using var failed = await SendAsync(client, "/protected", "203.0.113.50", AuthTestHost.Basic(user, "whatever password"));
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var blocked = await SendAsync(client, "/protected", "203.0.113.50", AuthTestHost.Basic(AuthTestHost.AdminName, AuthTestHost.AdminPassword));
        using var elsewhere = await SendAsync(client, "/protected", "203.0.113.51", AuthTestHost.Basic(AuthTestHost.AdminName, AuthTestHost.AdminPassword));

        Assert.Equal((HttpStatusCode)429, blocked.StatusCode);
        Assert.NotNull(blocked.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.OK, elsewhere.StatusCode);
    }

    [Fact]
    public async Task Failures_from_another_address_cannot_lock_the_account_out()
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?>
        {
            ["Opdsy:Security:AccountFailureLimit"] = "3",
        });
        using var client = host.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            using var failed = await SendAsync(client, "/protected", "203.0.113.60", AuthTestHost.Basic(AuthTestHost.ReaderName, "not the password"));
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var attacker = await SendAsync(client, "/protected", "203.0.113.60", AuthTestHost.Basic(AuthTestHost.ReaderName, AuthTestHost.ReaderPassword));
        using var owner = await SendAsync(client, "/protected", "198.51.100.7", AuthTestHost.Basic(AuthTestHost.ReaderName, AuthTestHost.ReaderPassword));

        Assert.Equal((HttpStatusCode)429, attacker.StatusCode);
        Assert.Equal(HttpStatusCode.OK, owner.StatusCode);
    }

    [Fact]
    public async Task App_passwords_still_authenticate_while_the_account_is_locked_from_that_address()
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?>
        {
            ["Opdsy:Security:AccountFailureLimit"] = "2",
        });
        var readerId = await host.WithDbAsync(db => db.Users.Where(u => u.UserName == AuthTestHost.ReaderName).Select(u => u.Id).SingleAsync());
        var created = await host.WithServiceAsync<Users.IAppPasswordService, Users.ServiceResult<Users.CreatedAppPassword>>(service =>
            service.CreateAsync(readerId, "Kobo", Users.AuditActor.System, Token));
        var appPassword = created.Value!.Password;
        using var client = host.CreateClient();

        for (var i = 0; i < 2; i++)
        {
            using var failed = await SendAsync(client, "/protected", "203.0.113.61", AuthTestHost.Basic(AuthTestHost.ReaderName, "not the password"));
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var main = await SendAsync(client, "/protected", "203.0.113.61", AuthTestHost.Basic(AuthTestHost.ReaderName, AuthTestHost.ReaderPassword));
        using var wrongToken = await SendAsync(client, "/protected", "203.0.113.61", AuthTestHost.Basic(AuthTestHost.ReaderName, new string('x', appPassword.Length)));
        using var device = await SendAsync(client, "/protected", "203.0.113.61", AuthTestHost.Basic(AuthTestHost.ReaderName, appPassword));

        using var afterDevice = await SendAsync(client, "/protected", "203.0.113.61", AuthTestHost.Basic(AuthTestHost.ReaderName, AuthTestHost.ReaderPassword));

        Assert.Equal((HttpStatusCode)429, main.StatusCode);
        Assert.Equal((HttpStatusCode)429, wrongToken.StatusCode);
        Assert.Equal(HttpStatusCode.OK, device.StatusCode);
        Assert.Equal((HttpStatusCode)429, afterDevice.StatusCode);
    }

    [Fact]
    public async Task Credentials_in_the_query_string_path_or_userinfo_never_authenticate()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient();

        using var query = await client.GetAsync(new Uri("/protected?user=admin&password=administrator%20secret&authorization=Basic%20YWRtaW46YWRtaW5pc3RyYXRvciBzZWNyZXQ=", UriKind.Relative), Token);
        using var userInfo = await client.GetAsync(new Uri("https://admin:administrator%20secret@localhost/protected"), Token);
        using var path = await client.GetAsync(new Uri("/admin:administrator%20secret/protected", UriKind.Relative), Token);

        await AssertChallengeAsync(query);
        await AssertChallengeAsync(userInfo);
        Assert.NotEqual(HttpStatusCode.OK, path.StatusCode);
    }

    [Fact]
    public async Task Basic_over_plain_http_is_refused_by_default()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword, https: false);

        using var response = await SendAsync(client, "/protected", "127.0.0.1");
        using var anonymous = host.CreateClient(https: false);
        using var challenge = await SendAsync(anonymous, "/protected", "127.0.0.1");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("HTTPS required", await response.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, challenge.StatusCode);
        Assert.Empty(challenge.Headers.WwwAuthenticate);
        Assert.False(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.AuthenticationSucceeded)));
    }

    [Theory]
    [InlineData("127.0.0.1", HttpStatusCode.OK)]
    [InlineData("::1", HttpStatusCode.OK)]
    [InlineData("192.168.0.4", HttpStatusCode.OK)]
    [InlineData("::ffff:192.168.0.4", HttpStatusCode.OK)]
    [InlineData("203.0.113.4", HttpStatusCode.Forbidden)]
    [InlineData("2001:db8::4", HttpStatusCode.Forbidden)]
    public async Task Plain_http_is_allowed_only_from_local_networks_when_enabled(string address, HttpStatusCode expected)
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?> { ["Opdsy:Security:AllowInsecureLocalHttp"] = "true" });
        using var client = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword, https: false);

        using var response = await SendAsync(client, "/protected", address);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Configured_local_networks_replace_the_defaults()
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?>
        {
            ["Opdsy:Security:AllowInsecureLocalHttp"] = "true",
            ["Opdsy:Security:LocalNetworks:0"] = "192.168.50.0/24",
        });
        using var client = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword, https: false);

        using var inside = await SendAsync(client, "/protected", "192.168.50.9");
        using var outside = await SendAsync(client, "/protected", "192.168.51.9");

        Assert.Equal(HttpStatusCode.OK, inside.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, outside.StatusCode);
    }

    [Fact]
    public async Task Anonymous_plain_http_challenge_from_a_local_network_returns_the_document_when_enabled()
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?> { ["Opdsy:Security:AllowInsecureLocalHttp"] = "true" });
        using var client = host.CreateClient(https: false);

        using var response = await SendAsync(client, "/protected", "10.0.0.8");

        await AssertChallengeAsync(response, "http://localhost/opds/auth");
    }

    [Fact]
    public async Task Forged_forwarded_proto_from_an_untrusted_address_does_not_count_as_https()
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?> { ["Opdsy:Security:TrustedProxies:0"] = "10.0.0.1" });
        using var client = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword, https: false);

        using var response = await SendAsync(client, "/protected", "203.0.113.20", forwardedProto: "https");
        using var trusted = await SendAsync(client, "/protected", "10.0.0.1", forwardedProto: "https");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, trusted.StatusCode);
    }

    [Fact]
    public async Task Forwarded_headers_are_ignored_when_no_proxies_are_trusted()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword, https: false);

        using var loopback = await SendAsync(client, "/protected", "127.0.0.1", forwardedProto: "https");
        using var remote = await SendAsync(client, "/protected", "203.0.113.5", forwardedProto: "https");

        Assert.Equal(HttpStatusCode.Forbidden, loopback.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, remote.StatusCode);
    }

    [Fact]
    public async Task Loopback_is_not_implicitly_trusted_when_other_proxies_are_configured()
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?> { ["Opdsy:Security:TrustedProxies:0"] = "10.0.0.1" });
        using var client = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword, https: false);

        using var loopback = await SendAsync(client, "/protected", "127.0.0.1", forwardedProto: "https");

        Assert.Equal(HttpStatusCode.Forbidden, loopback.StatusCode);
    }

    [Fact]
    public async Task Readers_are_forbidden_from_admin_endpoints()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var reader = host.CreateClient(AuthTestHost.ReaderName, AuthTestHost.ReaderPassword);

        using var response = await reader.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Admin_endpoints_refuse_anonymous_requests_without_a_basic_prompt()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var client = host.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Empty(response.Headers.WwwAuthenticate);
    }

    [Fact]
    public async Task Authentication_rate_limit_returns_problem_details_with_retry_after()
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?> { ["Opdsy:Security:AuthenticationPermitsPerMinute"] = "2" });
        using var client = host.CreateClient();

        for (var i = 0; i < 2; i++)
        {
            using var allowed = await SendAsync(client, "/api/setup", "203.0.113.70");
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var limited = await SendAsync(client, "/api/setup", "203.0.113.70");
        using var otherAddress = await SendAsync(client, "/api/setup", "203.0.113.71");

        Assert.Equal((HttpStatusCode)429, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        Assert.NotNull(limited.Headers.RetryAfter?.Delta);
        Assert.Equal(HttpStatusCode.OK, otherAddress.StatusCode);
    }

    [Fact]
    public async Task Search_rate_limit_is_partitioned_by_user()
    {
        await using var host = await AuthTestHost.StartAsync(new Dictionary<string, string?> { ["Opdsy:Security:SearchPermitsPerMinute"] = "1" });
        using var admin = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        using var reader = host.CreateClient(AuthTestHost.ReaderName, AuthTestHost.ReaderPassword);

        using var first = await admin.GetAsync(new Uri("/search", UriKind.Relative), Token);
        using var second = await admin.GetAsync(new Uri("/search", UriKind.Relative), Token);
        using var otherUser = await reader.GetAsync(new Uri("/search", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal((HttpStatusCode)429, second.StatusCode);
        Assert.Equal(HttpStatusCode.OK, otherUser.StatusCode);
    }

    [Fact]
    public async Task Logs_never_contain_credentials()
    {
        await using var host = await AuthTestHost.StartAsync();
        using var good = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword);
        using var bad = host.CreateClient(AuthTestHost.AdminName, "a different secret");
        using var plain = host.CreateClient(AuthTestHost.AdminName, AuthTestHost.AdminPassword, https: false);

        using var ok = await good.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        using var failed = await bad.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        using var refused = await SendAsync(plain, "/protected", "203.0.113.4");

        var header = AuthTestHost.Basic(AuthTestHost.AdminName, AuthTestHost.AdminPassword).Parameter!;
        foreach (var message in host.Logs.Messages)
        {
            Assert.DoesNotContain(AuthTestHost.AdminPassword, message, StringComparison.Ordinal);
            Assert.DoesNotContain("a different secret", message, StringComparison.Ordinal);
            Assert.DoesNotContain(header, message, StringComparison.Ordinal);
            Assert.DoesNotContain("AQAAAA", message, StringComparison.Ordinal);
        }

        Assert.Contains(host.Logs.Messages, m => m.Contains(AuditEventTypes.AuthenticationFailed, StringComparison.Ordinal));
        Assert.Contains(host.Logs.Messages, m => m.Contains("Refused credentials", StringComparison.Ordinal));
    }

    internal static async Task AssertChallengeAsync(HttpResponseMessage response, string documentUrl = "https://localhost/opds/auth")
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/opds-authentication+json", response.Content.Headers.ContentType?.MediaType);
        var challenge = Assert.Single(response.Headers.WwwAuthenticate);
        Assert.Equal("Basic", challenge.Scheme);
        Assert.Contains("realm=\"OPDSy Server\"", challenge.Parameter, StringComparison.Ordinal);
        Assert.Contains("<" + documentUrl + ">; rel=\"http://opds-spec.org/auth/document\"", string.Join(',', response.Headers.GetValues("Link")), StringComparison.Ordinal);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(documentUrl, document.RootElement.GetProperty("id").GetString());
    }

    internal static Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        string path,
        string remoteAddress,
        System.Net.Http.Headers.AuthenticationHeaderValue? authorization = null,
        string? forwardedProto = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Add(AuthTestHost.RemoteAddressHeader, remoteAddress);
        if (authorization is not null)
        {
            request.Headers.Authorization = authorization;
        }

        if (forwardedProto is not null)
        {
            request.Headers.Add("X-Forwarded-Proto", forwardedProto);
            request.Headers.Add("X-Forwarded-For", "198.51.100.30");
        }

        return client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
