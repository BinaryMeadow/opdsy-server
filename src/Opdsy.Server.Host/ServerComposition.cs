using Microsoft.Extensions.Options;
using Opdsy.Server.Admin;
using Opdsy.Server.Admin.Logs;
using Opdsy.Server.Auth;
using Opdsy.Server.Data;
using Opdsy.Server.Host.Opds;
using Opdsy.Server.Host.Operations;
using Opdsy.Server.Host.Web;
using Opdsy.Server.Library;
using Opdsy.Server.Library.Organisation;
using Opdsy.Server.Opds;
using Opdsy.Server.Opds.Access;
using Opdsy.Server.Opds.Web;
using Serilog;
using Serilog.Events;

namespace Opdsy.Server.Host;

public static class ServerComposition
{
    public static void AddOpdsyServer(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Configuration.AddOpdsyOverrides(
            builder.Configuration[OpdsyConfigurationSources.SecretsDirectoryKey]
            ?? OpdsyConfigurationSources.DefaultSecretsDirectory);

        builder.AddOpdsyLogging();

        builder.Services.AddOptions<ServerOptions>()
            .BindConfiguration(ServerOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        builder.WebHost.ConfigureKestrel((context, kestrel) =>
        {
            var port = context.Configuration.GetValue($"{ServerOptions.SectionName}:{nameof(ServerOptions.Port)}", 8080);
            if (port is >= 1 and <= 65535)
            {
                kestrel.ListenAnyIP(port);
            }
        });

        builder.Services.AddOpdsyProblemDetails();
        builder.Services.AddOpdsyCompression();
        builder.AddOpdsyOperations();
        builder.Services.AddOpdsyData(sp => sp.GetRequiredService<IOptions<ServerOptions>>().Value.ConfigDirectory);
        builder.Services.AddHostedService<DatabaseStartupService>();
        builder.Services.AddOpdsyLibrary();
        builder.Services.AddOpdsyAuth();
        builder.Services.AddOptions<AuthenticationDocumentOptions>()
            .Configure<IOptions<OpdsOptions>>((document, opds) => document.Title = opds.Value.Title);
        builder.Services.AddOpdsyOpds();
        builder.Services.AddOpdsyWebLibrary();
        builder.Services.AddOpdsyAdmin();
        builder.Services.AddOpdsyApiDocumentation();
        builder.Services.AddScoped<ICatalogueAccessPolicy, CatalogueAccessPolicy>();
        builder.Services.AddScoped<IPublicationFileResolver, LibraryFileResolver>();
        builder.Services.AddScoped<IAudiobookSource, AudiobookSource>();
        builder.Services.AddSingleton<ICoverImageSource, CoverImageSource>();
        builder.Services.AddSingleton<IPublicationPageSource, PublicationPageSource>();
        builder.Services.AddSingleton<IEpubContentSource, EpubContentSource>();
    }

    private static void AddOpdsyLogging(this WebApplicationBuilder builder) =>
        builder.Services.AddSerilog((services, logger) => logger
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .MinimumLevel.Override(RequestLogging.HostingDiagnosticsCategory, LevelAlias.Off)
            .MinimumLevel.Override(RequestLogging.RoutingCategory, LogEventLevel.Information)
            .Enrich.FromLogContext()
            .WriteTo.Console(new LocalTimestampFormatter(services.GetRequiredService<TimeProvider>()))
            .WriteTo.Sink(new LogBufferSink(services.GetRequiredService<LogBuffer>())), preserveStaticLogger: true);

    public static WebApplication UseOpdsyPipeline(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseOpdsyForwardedHeaders();
        app.UseSerilogRequestLogging(options => RequestLogging.Configure(options, app.Services.GetRequiredService<Serilog.ILogger>()));
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseOpdsyStaticContent();
        app.UseMiddleware<WebLibraryGateMiddleware>();
        app.UseOpdsyAuth();
        app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks(ReadinessChecks.ReadyPath, new() { Predicate = c => c.Tags.Contains(ReadinessChecks.ReadyTag), ResponseWriter = ReadinessChecks.WriteAsync }).AllowAnonymous();
        app.MapOpdsyMetrics();
        app.MapOpdsyAuth();
        app.MapOpdsyOpds(RateLimitPolicies.Search, RateLimitPolicies.Pages);
        app.MapOpdsyWebLibrary().RequireAuthorization(AuthConstants.SessionPolicy).RequireRateLimiting(RateLimitPolicies.Pages);
        app.MapOpdsyOrganisation(AuthConstants.AdminPolicy, RateLimitPolicies.Admin);
        app.MapOpdsyAdmin(AuthConstants.AdminPolicy, RateLimitPolicies.Admin);
        app.MapOpdsyAdminUi();
        if (app.Services.GetRequiredService<IOptions<ServerOptions>>().Value.ApiReference)
        {
            app.MapOpdsyApiDocumentation();
        }

        return app;
    }
}
