using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Testing;
using Serilog.Core;
using Serilog.Events;

namespace Opdsy.Server.Host.Tests;

public sealed class OpdsyServerFactory : WebApplicationFactory<Program>
{
    public const string RemoteAddressHeader = "X-Test-Remote-Address";

    private readonly Dictionary<string, string?> settings;
    private readonly string environment;
    private readonly Action<IServiceCollection>? configureServices;

    public OpdsyServerFactory(IDictionary<string, string?>? overrides = null, string environment = "Production", Action<IServiceCollection>? configureServices = null)
    {
        this.environment = environment;
        this.configureServices = configureServices;
        ConfigDirectory = Directory.CreateTempSubdirectory("opdsy-host-").FullName;
        settings = new Dictionary<string, string?>
        {
            ["Opdsy:ConfigDirectory"] = ConfigDirectory,
            ["Opdsy:SecretsDirectory"] = Path.Combine(ConfigDirectory, "secrets"),
            ["Opdsy:Updates:Enabled"] = "false",
            [WebHostDefaults.StaticWebAssetsKey] = Path.Combine(ConfigDirectory, "no-static-web-assets.json"),
        };
        foreach (var (key, value) in overrides ?? new Dictionary<string, string?>())
        {
            settings[key] = value;
        }

        ClientOptions.BaseAddress = new Uri("https://localhost");
    }

    public string ConfigDirectory { get; }

    public ConcurrentQueue<LogEvent> LogEvents { get; } = new();

    public string SecretsDirectory => Path.Combine(ConfigDirectory, "secrets");

    public static AuthenticationHeaderValue Basic(string userName, string password) =>
        new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(userName + ":" + password)));

    public new HttpClient CreateClient() =>
        CreateDefaultClient(ClientOptions.BaseAddress, new RedirectHandler(), new AntiforgeryHandler());

    public HttpClient CreateClient(string userName, string password)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = Basic(userName, password);
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment(environment);
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(s =>
        {
            s.AddTransient<IStartupFilter, RemoteAddressStartupFilter>();
            s.AddSingleton<ILogEventSink>(new CapturingSink(LogEvents));
            configureServices?.Invoke(s);
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        using (var connection = new SqliteConnection(DataServiceCollectionExtensions.BuildConnectionString(ConfigDirectory)))
        {
            SqliteConnection.ClearPool(connection);
        }

        Directory.Delete(ConfigDirectory, recursive: true);
    }

    private sealed class CapturingSink(ConcurrentQueue<LogEvent> events) : ILogEventSink
    {
        public void Emit(LogEvent logEvent) => events.Enqueue(logEvent);
    }

    private sealed class RemoteAddressStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(RemoteAddressHeader, out var value) && IPAddress.TryParse(value, out var address))
                {
                    context.Connection.RemoteIpAddress = address;
                }

                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
