using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Auth.Users;

namespace Opdsy.Server.Auth.Tests;

public sealed class SetupTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Setup_creates_the_first_administrator_once()
    {
        await using var host = await AuthTestHost.StartAsync(seedUsers: false);
        using var client = host.CreateClient();

        using var status = await client.GetAsync(new Uri("/api/setup", UriKind.Relative), Token);
        Assert.Equal("{\"setupRequired\":true}", await status.Content.ReadAsStringAsync(Token));

        using var created = await client.PostAsJsonAsync(new Uri("/api/setup", UriKind.Relative), new { userName = " owner ", password = "first owner secret", displayName = " Faesel " }, Token);
        var body = await created.Content.ReadAsStringAsync(Token);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using (var json = JsonDocument.Parse(body))
        {
            Assert.Equal("owner", json.RootElement.GetProperty("userName").GetString());
            Assert.Equal("admin", json.RootElement.GetProperty("role").GetString());
            Assert.Equal("Faesel", json.RootElement.GetProperty("displayName").GetString());
        }

        Assert.DoesNotContain("first owner secret", body, StringComparison.Ordinal);
        Assert.DoesNotContain("passwordHash", body, StringComparison.OrdinalIgnoreCase);

        using var again = await client.PostAsJsonAsync(new Uri("/api/setup", UriKind.Relative), new { userName = "intruder", password = "intruder secret!" }, Token);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("application/problem+json", again.Content.Headers.ContentType?.MediaType);

        using var after = await client.GetAsync(new Uri("/api/setup", UriKind.Relative), Token);
        Assert.Equal("{\"setupRequired\":false}", await after.Content.ReadAsStringAsync(Token));
        using var owner = host.CreateClient("owner", "first owner secret");
        using var signedIn = await owner.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        using var intruder = host.CreateClient("intruder", "intruder secret!");
        using var refused = await intruder.GetAsync(new Uri("/protected", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);

        var types = await host.WithDbAsync(db => db.AuditEvents.Select(e => e.Type).ToListAsync());
        Assert.Contains(AuditEventTypes.SetupCompleted, types);
        Assert.Contains(AuditEventTypes.SetupRejected, types);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"userName\":\"owner\",\"password\":\"short\"}")]
    [InlineData("{\"userName\":\"own:er\",\"password\":\"long enough secret\"}")]
    [InlineData("{\"userName\":\"owner\",\"password\":\"long enough secret\",\"displayName\":\"0123456789012345678901234567890123456789012345678901234567890123456789\"}")]
    public async Task Setup_rejects_invalid_requests(string json)
    {
        await using var host = await AuthTestHost.StartAsync(seedUsers: false);
        using var client = host.CreateClient();

        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(new Uri("/api/setup", UriKind.Relative), content, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(await host.WithServiceAsync<ISetupService, bool>(s => s.IsSetupRequiredAsync(Token)));
    }

    [Fact]
    public async Task Setup_over_plain_http_is_refused_unless_local_http_is_allowed()
    {
        await using var host = await AuthTestHost.StartAsync(seedUsers: false);
        using var client = host.CreateClient(https: false);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/setup", UriKind.Relative))
        {
            Content = JsonContent.Create(new { userName = "owner", password = "first owner secret" }),
        };

        using var response = await client.SendAsync(request, Token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True(await host.WithServiceAsync<ISetupService, bool>(s => s.IsSetupRequiredAsync(Token)));
    }

    [Fact]
    public async Task Concurrent_setup_requests_create_exactly_one_administrator()
    {
        await using var host = await AuthTestHost.StartAsync(seedUsers: false);
        using var client = host.CreateClient();

        var attempts = Enumerable.Range(0, 12).Select(async i =>
        {
            using var response = await client.PostAsJsonAsync(
                new Uri("/api/setup", UriKind.Relative),
                new { userName = "owner" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), password = "first owner secret" },
                Token);
            return response.StatusCode;
        });
        var results = await Task.WhenAll(attempts);

        Assert.Single(results, s => s == HttpStatusCode.Created);
        Assert.Equal(11, results.Count(s => s == HttpStatusCode.Conflict));
        Assert.Equal(1, await host.WithDbAsync(db => db.Users.CountAsync(u => u.IsAdmin)));
    }

    [Fact]
    public async Task Concurrent_service_calls_create_exactly_one_administrator()
    {
        await using var host = await AuthTestHost.StartAsync(seedUsers: false);
        var setup = host.Services.GetRequiredService<ISetupService>();

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => setup.CreateFirstAdministratorAsync(
            "admin" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), "concurrent secret", null, AuditActor.System, AuditEventTypes.SetupCompleted, Token))));

        Assert.Single(results, r => r.Succeeded);
        Assert.All(results.Where(r => !r.Succeeded), r => Assert.Equal(ServiceErrorKind.Conflict, r.Error!.Kind));
    }

    [Fact]
    public async Task Bootstrap_creates_the_administrator_from_configuration_only_when_none_exists()
    {
        await using var host = await AuthTestHost.StartAsync(
            new Dictionary<string, string?> { ["Opdsy:Setup:AdminUser"] = "boot", ["Opdsy:Setup:AdminPassword"] = "bootstrap secret" },
            seedUsers: false);
        using var client = host.CreateClient("boot", "bootstrap secret");

        using var response = await client.GetAsync(new Uri("/protected", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(await host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Type == AuditEventTypes.BootstrapAdminCreated)));
        Assert.Contains(host.Logs.Messages, m => m.Contains("Created the first administrator", StringComparison.Ordinal));
        Assert.DoesNotContain(host.Logs.Messages, m => m.Contains("bootstrap secret", StringComparison.Ordinal));

        var bootstrap = host.Services.GetServices<IHostedService>().OfType<AdminBootstrapService>().Single();
        await bootstrap.StartAsync(Token);
        await bootstrap.StopAsync(Token);
        Assert.Contains(host.Logs.Messages, m => m.Contains("Ignored the configured setup administrator", StringComparison.Ordinal));
        Assert.Equal(1, await host.WithDbAsync(db => db.Users.CountAsync()));
    }

    [Fact]
    public async Task Bootstrap_is_ignored_when_an_administrator_already_exists()
    {
        await using var host = await AuthTestHost.StartAsync();
        var bootstrap = new AdminBootstrapService(
            host.Services.GetRequiredService<ISetupService>(),
            Options.Create(new SetupOptions { AdminUser = "admin", AdminPassword = "a replacement secret" }),
            host.Services.GetRequiredService<ILogger<AdminBootstrapService>>());

        await bootstrap.StartAsync(Token);
        using var replaced = host.CreateClient("admin", "a replacement secret");
        using var response = await replaced.GetAsync(new Uri("/protected", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(host.Logs.Messages, m => m.Contains("Ignored the configured setup administrator", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Bootstrap_reports_a_conflicting_user_name()
    {
        await using var host = await AuthTestHost.StartAsync(
            new Dictionary<string, string?> { ["Opdsy:Setup:AdminUser"] = "reader", ["Opdsy:Setup:AdminPassword"] = "bootstrap secret" },
            seedUsers: false);
        await host.WithDbAsync(async db =>
        {
            db.Users.RemoveRange(db.Users);
            db.Users.Add(new Data.Entities.User { UserName = "reader", PasswordHash = "x", IsAdmin = false });
            return await db.SaveChangesAsync();
        });
        var bootstrap = host.Services.GetServices<IHostedService>().OfType<AdminBootstrapService>().Single();

        await bootstrap.StartAsync(Token);

        Assert.Contains(host.Logs.Messages, m => m.Contains("Could not create the configured setup administrator", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Startup_warns_when_setup_is_pending()
    {
        await using var host = await AuthTestHost.StartAsync(seedUsers: false);

        Assert.Contains(host.Logs.Messages, m => m.Contains("No administrator exists", StringComparison.Ordinal));
    }
}
