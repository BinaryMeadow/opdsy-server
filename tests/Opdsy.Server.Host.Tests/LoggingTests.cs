using System.Globalization;
using System.Net;
using Serilog.Events;

namespace Opdsy.Server.Host.Tests;

public sealed class LoggingTests
{
    private const string AdminUser = "logadmin";
    private const string AdminPassword = "log-test-secret-9f3k";

    private static readonly string[] LeakyPaths =
    [
        $"/opds/v2?username={AdminUser}&password={AdminPassword}",
        $"/opds/v2/libraries?apikey={AdminPassword}",
        $"/opds/v2?authorization=Basic%20{AdminPassword}",
        $"/{AdminUser}:{AdminPassword}/opds/v2",
        $"/opds/v2/publications/{AdminPassword}",
    ];

    [Fact]
    public async Task Logs_never_contain_credentials_from_headers_query_strings_or_paths()
    {
        await using var factory = new OpdsyServerFactory(new Dictionary<string, string?>
        {
            ["Opdsy:Setup:AdminUser"] = AdminUser,
            ["Opdsy:Setup:AdminPassword"] = AdminPassword,
            ["Serilog:MinimumLevel:Default"] = "Verbose",
            ["Serilog:MinimumLevel:Override:Microsoft.AspNetCore"] = "Verbose",
        });
        var cancellationToken = TestContext.Current.CancellationToken;
        using (var anonymous = factory.CreateClient())
        {
            foreach (var path in LeakyPaths)
            {
                using var response = await anonymous.GetAsync(new Uri(path, UriKind.Relative), cancellationToken);
                Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
            }
        }

        using (var wrong = factory.CreateClient(AdminUser, AdminPassword + "x"))
        using (var response = await wrong.GetAsync(new Uri("/opds/v2", UriKind.Relative), cancellationToken))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using (var right = factory.CreateClient(AdminUser, AdminPassword))
        using (var response = await right.GetAsync(new Uri($"/opds/v2?password={AdminPassword}", UriKind.Relative), cancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var token = OpdsyServerFactory.Basic(AdminUser, AdminPassword).Parameter!;
        string[] secrets = [AdminPassword, token, "Basic "];
        var leaks = factory.LogEvents
            .Where(e => secrets.Any(secret => Render(e).Contains(secret, StringComparison.Ordinal)))
            .Select(e => e.MessageTemplate.Text + " [" + string.Join(", ", e.Properties.Keys) + "]");
        Assert.Empty(leaks);
        Assert.Contains(factory.LogEvents, e => Path(e) == "/opds/v2/");
        Assert.Contains(factory.LogEvents, e => Path(e) == "(no matching route)");
        Assert.Contains(factory.LogEvents, e => e.MessageTemplate.Text.StartsWith("Audit ", StringComparison.Ordinal));
    }

    private static string? Path(LogEvent logEvent) =>
        logEvent.Properties.TryGetValue("RequestPath", out var value) && value is ScalarValue { Value: string path } ? path : null;

    private static string Render(LogEvent logEvent) =>
        logEvent.RenderMessage(CultureInfo.InvariantCulture) + " "
        + string.Join(' ', logEvent.Properties.Select(p => p.Key + "=" + p.Value.ToString()))
        + " " + logEvent.Exception;
}
