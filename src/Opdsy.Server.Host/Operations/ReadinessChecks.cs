using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Host.Operations;

public static class ReadinessChecks
{
    public const string ReadyTag = "ready";
    public const string ReadyPath = "/health/ready";

    public static IHealthChecksBuilder AddOpdsyReadiness(this IHealthChecksBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCheck<DatabaseHealthCheck>("database", tags: [ReadyTag]);
        builder.AddCheck<LibraryRootsHealthCheck>("libraries", tags: [ReadyTag]);
        return builder;
    }

    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(report);
        context.Response.ContentType = "application/json; charset=utf-8";
        var body = new ReadinessReport(
            report.Status.ToString().ToLowerInvariant(),
            report.Entries.ToDictionary(e => e.Key, e => new ReadinessEntry(e.Value.Status.ToString().ToLowerInvariant(), e.Value.Description), StringComparer.Ordinal));
        return JsonSerializer.SerializeAsync(context.Response.Body, body, ReadinessJsonContext.Default.ReadinessReport, context.RequestAborted);
    }
}

public sealed record ReadinessEntry(string Status, string? Description);

public sealed record ReadinessReport(string Status, IReadOnlyDictionary<string, ReadinessEntry> Checks);

[System.Text.Json.Serialization.JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
[System.Text.Json.Serialization.JsonSerializable(typeof(ReadinessReport))]
internal sealed partial class ReadinessJsonContext : System.Text.Json.Serialization.JsonSerializerContext;

internal sealed class LibraryRootsHealthCheck(LibraryCatalogue catalogue) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var unavailable = catalogue.ConfiguredLibraryIds
            .Select(catalogue.DefinitionOf)
            .OfType<Library.Configuration.ResolvedLibrary>()
            .Where(l => !Directory.Exists(l.RootPath))
            .Count();
        return Task.FromResult(unavailable == 0
            ? HealthCheckResult.Healthy("All library roots are available.")
            : HealthCheckResult.Unhealthy(unavailable == 1 ? "1 library root is unavailable." : $"{unavailable} library roots are unavailable."));
    }
}

internal sealed class DatabaseHealthCheck(IServiceScopeFactory scopes) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
            return await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy("The database is available.")
                : HealthCheckResult.Unhealthy("The database is unavailable.");
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return HealthCheckResult.Unhealthy("The database is unavailable.");
        }
    }
}
