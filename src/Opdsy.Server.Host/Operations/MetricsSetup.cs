using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Opdsy.Server.Library.Diagnostics;
using OpenTelemetry.Metrics;

namespace Opdsy.Server.Host.Operations;

public static class MetricsSetup
{
    public static void AddOpdsyOperations(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddHealthChecks().AddOpdsyReadiness();
        builder.Services.AddOptions<MetricsOptions>().BindConfiguration(MetricsOptions.SectionName).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<MetricsOptions>, MetricsOptionsValidator>();
        if (!builder.Configuration.GetValue<bool>($"{MetricsOptions.SectionName}:{nameof(MetricsOptions.Enabled)}"))
        {
            return;
        }

        builder.Services.AddOpenTelemetry().WithMetrics(metrics => metrics
            .AddMeter(LibraryMetrics.MeterName)
            .AddAspNetCoreInstrumentation()
            .AddPrometheusExporter());
    }

    public static void MapOpdsyMetrics(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var options = app.Services.GetRequiredService<IOptions<MetricsOptions>>().Value;
        if (!options.Enabled || app.Services.GetService<MeterProvider>() is null)
        {
            return;
        }

        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(options.Token!));
        app.MapPrometheusScrapingEndpoint(options.Path, null, branch => branch.Use((context, next) => IsAuthorised(context, expected)
                ? next(context)
                : Unauthorised(context)), null)
            .AllowAnonymous()
            .ExcludeFromDescription();
    }

    private static bool IsAuthorised(HttpContext context, byte[] expected)
    {
        var header = context.Request.Headers.Authorization.ToString();
        const string scheme = "Bearer ";
        if (!header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var supplied = SHA256.HashData(Encoding.UTF8.GetBytes(header[scheme.Length..].Trim()));
        return CryptographicOperations.FixedTimeEquals(supplied, expected);
    }

    private static Task Unauthorised(HttpContext context)
    {
        context.Response.Headers.WWWAuthenticate = "Bearer realm=\"metrics\"";
        return Results.Problem("A valid metrics token is required.", statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorised").ExecuteAsync(context);
    }
}
