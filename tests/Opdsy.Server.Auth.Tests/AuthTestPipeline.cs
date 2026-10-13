using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Auth.Access;
using Opdsy.Server.Data;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Auth.Tests;

internal static class AuthTestPipeline
{
    public static void Configure(WebApplication app)
    {
        app.Use((context, next) =>
        {
            if (context.Request.Headers.TryGetValue(AuthTestHost.RemoteAddressHeader, out var value) && IPAddress.TryParse(value, out var address))
            {
                context.Connection.RemoteIpAddress = address;
            }

            return next(context);
        });
        app.UseOpdsyForwardedHeaders();
        app.UseStatusCodePages();
        app.UseOpdsyAuth();
        MapEndpoints(app);
    }

    public static void AddServices(WebApplicationBuilder builder, IDictionary<string, string?>? settings, TestDirectory directory, TimeProvider time, ILoggerProvider logs)
    {
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(logs);
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
        builder.Configuration.AddInMemoryCollection(settings ?? new Dictionary<string, string?>());
        builder.Services.AddProblemDetails();
        builder.Services.AddSingleton(time);
        builder.Services.AddOpdsyData(_ => directory.Path);
        builder.Services.AddOpdsyAuth();
    }

    private static void MapEndpoints(WebApplication app)
    {
        app.MapOpdsyAuth();
        app.MapGet("/protected", (HttpContext context) => Results.Text(context.User.Identity!.Name)).RequireAuthorization();
        app.MapGet("/catalogue", async (HttpContext context, ILibraryAccessService access) =>
        {
            var decision = await access.ResolveAsync(context, context.RequestAborted);
            return decision.Outcome == LibraryAccessOutcome.Challenge
                ? Results.Challenge()
                : Results.Json(new { decision.IsAnonymous, LibraryIds = decision.LibraryIds.Order().ToArray() });
        });
        app.MapGet("/search", () => "ok").RequireRateLimiting(RateLimitPolicies.Search);
    }
}
