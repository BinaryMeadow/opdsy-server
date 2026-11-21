using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Auth.Tests;

internal sealed class AuthTestHost : IAsyncDisposable
{
    public const string RemoteAddressHeader = "X-Test-Remote-Address";
    public const string AdminName = "admin";
    public const string AdminPassword = "administrator secret";
    public const string ReaderName = "reader";
    public const string ReaderPassword = "reader secret pw";

    private readonly WebApplication app;
    private readonly TestDirectory directory;

    private AuthTestHost(WebApplication app, TestDirectory directory, ManualTimeProvider time, CapturingLoggerProvider logs)
    {
        this.app = app;
        this.directory = directory;
        Time = time;
        Logs = logs;
    }

    public ManualTimeProvider Time { get; }

    public CapturingLoggerProvider Logs { get; }

    public IServiceProvider Services => app.Services;

    public static async Task<AuthTestHost> StartAsync(IDictionary<string, string?>? settings = null, bool seedUsers = true)
    {
        var directory = new TestDirectory("opdsy-auth-");
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var logs = new CapturingLoggerProvider();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production", ApplicationName = typeof(AuthTestHost).Assembly.GetName().Name });
        builder.WebHost.UseTestServer();
        AuthTestPipeline.AddServices(builder, settings, directory, time, logs);

        var app = builder.Build();
        AuthTestPipeline.Configure(app);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<OpdsyDbContext>().Database.MigrateAsync();
        }

        await app.StartAsync();
        var host = new AuthTestHost(app, directory, time, logs);
        if (seedUsers)
        {
            await host.SeedUsersAsync();
        }

        return host;
    }

    public HttpClient CreateClient(string? userName = null, string? password = null, bool https = true)
    {
#pragma warning disable CA2000
        var client = new HttpClient(new AntiforgeryHandler(app.GetTestServer().CreateHandler()), disposeHandler: true);
#pragma warning restore CA2000
        client.BaseAddress = new Uri(https ? "https://localhost" : "http://localhost");
        if (userName is not null)
        {
            client.DefaultRequestHeaders.Authorization = Basic(userName, password ?? string.Empty);
        }

        return client;
    }

    public static AuthenticationHeaderValue Basic(string userName, string password) =>
        new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(userName + ":" + password)));

    public async Task<T> WithDbAsync<T>(Func<OpdsyDbContext, Task<T>> action)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<OpdsyDbContext>());
    }

    public async Task<T> WithServiceAsync<TService, T>(Func<TService, Task<T>> action)
        where TService : notnull
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async Task<int> AddLibraryAsync(string name, bool restricted = false, bool allowAnonymous = false)
    {
        return await WithDbAsync(async db =>
        {
            var library = new Library { Name = name, RootPath = "/books/" + name, IsRestricted = restricted, AllowAnonymous = allowAnonymous };
            db.Libraries.Add(library);
            await db.SaveChangesAsync();
            return library.Id;
        });
    }

    private async Task SeedUsersAsync()
    {
        var setup = app.Services.GetRequiredService<ISetupService>();
        var admin = await setup.CreateFirstAdministratorAsync(AdminName, AdminPassword, null, AuditActor.System, AuditEventTypes.SetupCompleted, CancellationToken.None);
        if (!admin.Succeeded)
        {
            throw new InvalidOperationException(admin.Error!.Message);
        }

        var reader = await WithServiceAsync<IUserService, ServiceResult<UserSummary>>(users =>
            users.CreateAsync(ReaderName, ReaderPassword, AuthConstants.ReaderRole, AuditActor.System, CancellationToken.None));
        if (!reader.Succeeded)
        {
            throw new InvalidOperationException(reader.Error!.Message);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
        using (var connection = new SqliteConnection(DataServiceCollectionExtensions.BuildConnectionString(directory.Path)))
        {
            SqliteConnection.ClearPool(connection);
        }

        directory.Dispose();
        Logs.Dispose();
    }
}
