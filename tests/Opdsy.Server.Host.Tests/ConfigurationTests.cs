using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Opdsy.Server.Host.Tests;

public sealed class ConfigurationTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("70000")]
    public async Task Invalid_port_stops_start_up_with_clear_message(string port)
    {
        var ex = await StartWithAsync("Opdsy:Port", port);

        Assert.Contains("Opdsy:Port must be between 1 and 65535.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_config_directory_stops_start_up()
    {
        var ex = await StartWithAsync("Opdsy:ConfigDirectory", "");

        Assert.Contains("Opdsy:ConfigDirectory is required.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Secret_file_overrides_json_settings()
    {
        var secrets = Directory.CreateTempSubdirectory("opdsy-secrets-");
        try
        {
            File.WriteAllText(Path.Combine(secrets.FullName, "Opdsy__BooksDirectory"), "/srv/books");
            using var json = new MemoryStream(Encoding.UTF8.GetBytes("""{ "Opdsy": { "BooksDirectory": "/books" } }"""));

            var configuration = new ConfigurationBuilder()
                .AddJsonStream(json)
                .AddOpdsyOverrides(secrets.FullName)
                .Build();

            Assert.Equal("/srv/books", configuration["Opdsy:BooksDirectory"]);
        }
        finally
        {
            secrets.Delete(recursive: true);
        }
    }

    [Fact]
    public void Missing_secrets_directory_is_ignored()
    {
        var configuration = new ConfigurationBuilder()
            .AddOpdsyOverrides(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")))
            .Build();

        Assert.Null(configuration["Opdsy:DoesNotExist"]);
    }

    private static async Task<OptionsValidationException> StartWithAsync(string key, string value)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Opdsy:SecretsDirectory"] = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")),
            ["Opdsy:ConfigDirectory"] = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")),
            [key] = value,
        });
        builder.WebHost.UseTestServer();
        builder.AddOpdsyServer();
        await using var app = builder.Build();

        return await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync(TestContext.Current.CancellationToken));
    }
}
