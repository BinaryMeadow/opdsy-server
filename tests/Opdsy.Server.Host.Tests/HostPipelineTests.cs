using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Opdsy.Server.Host.Tests;

public sealed class HostPipelineTests
{
    [Fact]
    public async Task Liveness_endpoint_returns_ok()
    {
        await using var factory = new OpdsyServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_path_returns_problem_details_without_stack_trace()
    {
        await using var factory = new OpdsyServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/missing", UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"status\":404", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        Assert.DoesNotContain(" at ", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_up_creates_database_in_config_directory()
    {
        await using var factory = new OpdsyServerFactory();
        using var client = factory.CreateClient();

        Assert.True(File.Exists(Path.Combine(factory.ConfigDirectory, "opdsy.db")));
    }

    [Fact]
    public async Task Database_lock_timeouts_return_service_unavailable_with_retry_after()
    {
        await using var factory = new OpdsyServerFactory(configureServices: s => s.AddSingleton<IStartupFilter, ThrowingStartupFilter>());
        using var client = factory.CreateClient();

        using var busy = await client.GetAsync(new Uri("/test-throw?code=5", UriKind.Relative), TestContext.Current.CancellationToken);
        using var other = await client.GetAsync(new Uri("/test-throw?code=1", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, busy.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(30), busy.Headers.RetryAfter?.Delta);
        Assert.Contains("The database is busy", await busy.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.InternalServerError, other.StatusCode);
    }

    private sealed class ThrowingStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Use((HttpContext context, RequestDelegate _) => context.Request.Path == "/test-throw"
                ? throw new DbUpdateException("Save failed.", new SqliteException("database is locked", int.Parse(context.Request.Query["code"]!, System.Globalization.CultureInfo.InvariantCulture)))
                : Task.CompletedTask);
        };
    }
}
