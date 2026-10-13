using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Data;
using Opdsy.Server.Opds.Access;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Opds.Tests;

internal sealed class OpdsTestHost : IAsyncDisposable
{
    private readonly WebApplication app;

    private OpdsTestHost(WebApplication app, TestDirectory directory)
    {
        this.app = app;
        Directory = directory;
        Client = app.GetTestClient();
    }

    public TestDirectory Directory { get; }

    public HttpClient Client { get; }

    public IServiceProvider Services => app.Services;

    public TestAccess Access => app.Services.GetRequiredService<TestAccess>();

    public static async Task<OpdsTestHost> StartAsync(string environment = "Production", int? pageSize = null, Action<IServiceCollection>? configure = null)
    {
        var directory = new TestDirectory("opdsy-opds-");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment, ApplicationName = typeof(OpdsTestHost).Assembly.GetName().Name });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        if (pageSize is { } size)
        {
            builder.Configuration.AddInMemoryCollection([new("Opdsy:Opds:PageSize", size.ToString(System.Globalization.CultureInfo.InvariantCulture))]);
        }

        AddServices(builder.Services, directory);
        configure?.Invoke(builder.Services);
        var app = builder.Build();
        app.UseStatusCodePages();
        app.UseAuthentication();
        app.MapOpdsyOpds(pageRateLimitPolicy: null);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<OpdsyDbContext>().Database.MigrateAsync();
        }

        await app.StartAsync();
        return new OpdsTestHost(app, directory);
    }

    private static void AddServices(IServiceCollection services, TestDirectory directory)
    {
        services.AddProblemDetails();
        services.AddOpdsyData(_ => directory.Path);
        services.AddOpdsyOpds();
        services.AddSingleton<TestAccess>();
        services.AddScoped<ICatalogueAccessPolicy, TestAccessPolicy>();
        services.AddAuthentication(TestAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SchemeName, null);
        services.AddScoped<IPublicationFileResolver, FakeFileResolver>();
        services.AddSingleton<ICoverImageSource>(new FakeCoverSource(directory.CreateDirectory("covers")));
        services.AddSingleton<FakePageSource>();
        services.AddSingleton<IPublicationPageSource>(sp => sp.GetRequiredService<FakePageSource>());
        services.AddSingleton<AudiobookFakeState>();
        services.AddScoped<IAudiobookSource, FakeAudiobookSource>();
    }

    public async Task SeedAsync(Func<OpdsyDbContext, Task> seed)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        await seed(db);
        await db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.StopAsync();
        await app.DisposeAsync();
        using (var connection = new SqliteConnection(DataServiceCollectionExtensions.BuildConnectionString(Directory.Path)))
        {
            SqliteConnection.ClearPool(connection);
        }

        Directory.Dispose();
    }
}

internal sealed class TestAccess
{
    public bool Challenge { get; set; }

    public bool IsAnonymous { get; set; }

    public IReadOnlySet<int>? LibraryIds { get; set; }

    public int? UserId { get; set; }
}

internal sealed class TestAccessPolicy(TestAccess access, OpdsyDbContext db) : ICatalogueAccessPolicy
{
    public async Task<CatalogueAccess> ResolveAsync(Microsoft.AspNetCore.Http.HttpContext context, CancellationToken cancellationToken)
    {
        if (access.Challenge)
        {
            return CatalogueAccess.Challenge;
        }

        var ids = access.LibraryIds ?? (await db.Libraries.Select(l => l.Id).ToListAsync(cancellationToken)).ToHashSet();
        return new CatalogueAccess(CatalogueAccessOutcome.Allowed, ids, access.IsAnonymous, access.UserId);
    }
}

internal sealed class TestAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
}
