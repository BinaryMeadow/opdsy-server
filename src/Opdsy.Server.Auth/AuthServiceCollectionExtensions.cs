using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Opdsy.Server.Auth.Access;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Credentials;
using Opdsy.Server.Auth.Endpoints;
using Opdsy.Server.Auth.Http;
using Opdsy.Server.Auth.Sessions;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Auth.WebLibrary;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Auth;

public static class AuthServiceCollectionExtensions
{
    public static IServiceCollection AddOpdsyAuth(this IServiceCollection services)
    {
        services.AddOptions<SecurityOptions>().BindConfiguration(SecurityOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<SetupOptions>().BindConfiguration(SetupOptions.SectionName).ValidateOnStart();
        services.AddOptions<AuthenticationDocumentOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<WebLibraryOptions>().BindConfiguration(WebLibraryOptions.SectionName);
        services.AddSingleton<IValidateOptions<SecurityOptions>, SecurityOptionsValidator>();
        services.AddSingleton<IValidateOptions<SetupOptions>, SetupOptionsValidator>();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.TryAddSingleton<DummyPasswordHash>();
        services.TryAddSingleton<VerifiedCredentialCache>();
        services.TryAddSingleton<LoginThrottle>();
        services.TryAddSingleton<SuccessfulSignInTracker>();
        services.TryAddSingleton<TransportPolicy>();
        services.TryAddSingleton<AuthenticationDocumentWriter>();
        services.TryAddSingleton<IAuditLog, AuditLog>();
        services.TryAddSingleton<ISetupService, SetupService>();
        services.TryAddSingleton<WebLibraryState>();
        services.TryAddScoped<CredentialVerifier>();
        services.TryAddScoped<IUserService, UserService>();
        services.TryAddScoped<IAppPasswordService, AppPasswordService>();
        services.TryAddScoped<ILibraryAccessService, LibraryAccessService>();
        services.TryAddScoped<Opdsy.Server.Auth.Transfer.UserTransfer>();
        services.AddHostedService<AdminBootstrapService>();

        services.AddAuthentication(AuthConstants.DefaultScheme)
            .AddPolicyScheme(AuthConstants.DefaultScheme, null, o => o.ForwardDefaultSelector = CookieSessionConfiguration.SelectScheme)
            .AddScheme<AuthenticationSchemeOptions, BasicAuthenticationHandler>(AuthConstants.Scheme, null)
            .AddCookie(AuthConstants.CookieScheme, CookieSessionConfiguration.ConfigureCookie);
        services.AddAntiforgery(CookieSessionConfiguration.ConfigureAntiforgery);
        services.AddAuthorizationBuilder()
            .AddPolicy(AuthConstants.AdminPolicy, p => p.RequireAuthenticatedUser().RequireRole(AuthConstants.AdminRole))
            .AddPolicy(AuthConstants.SessionPolicy, p => p.AddAuthenticationSchemes(AuthConstants.CookieScheme).RequireAuthenticatedUser());

        services.AddOptions<ForwardedHeadersOptions>().Configure<IOptions<SecurityOptions>>(ConfigureForwardedHeaders);
        services.AddRateLimiter(ConfigureRateLimiter);
        return services;
    }

    public static IApplicationBuilder UseOpdsyForwardedHeaders(this IApplicationBuilder app) => app.UseForwardedHeaders();

    public static IApplicationBuilder UseOpdsyAuth(this IApplicationBuilder app)
    {
        app.UseRouting();
        app.UseMiddleware<TransportSecurityMiddleware>();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.UseMiddleware<AntiforgeryMiddleware>();
        return app;
    }

    public static IEndpointRouteBuilder MapOpdsyAuth(this IEndpointRouteBuilder endpoints)
    {
        AuthEndpoints.Map(endpoints);
        SessionEndpoints.Map(endpoints);
        return endpoints;
    }

    internal static void ConfigureForwardedHeaders(ForwardedHeadersOptions forwarded, IOptions<SecurityOptions> security)
    {
        var trusted = NetworkRanges.ParseAll(security.Value.TrustedProxies);
        forwarded.KnownProxies.Clear();
        forwarded.KnownIPNetworks.Clear();
        forwarded.ForwardLimit = null;
        forwarded.ForwardedHeaders = trusted.Count == 0
            ? ForwardedHeaders.None
            : ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
        foreach (var network in trusted)
        {
            forwarded.KnownIPNetworks.Add(network);
        }
    }

    private static void ConfigureRateLimiter(RateLimiterOptions limiter)
    {
        limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        limiter.OnRejected = (context, _) =>
        {
            var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var value) ? value : TimeSpan.FromMinutes(1);
            return new ValueTask(AuthProblems.TooManyRequestsAsync(context.HttpContext, retryAfter, "The rate limit for this resource has been exceeded. Try again later."));
        };
        limiter.AddPolicy(RateLimitPolicies.Authentication, context =>
            Partition(context, byUser: false, o => o.AuthenticationPermitsPerMinute));
        limiter.AddPolicy(RateLimitPolicies.Search, context =>
            Partition(context, byUser: true, o => o.SearchPermitsPerMinute));
        limiter.AddPolicy(RateLimitPolicies.Pages, context =>
            Partition(context, byUser: true, o => o.PagePermitsPerMinute));
        limiter.AddPolicy(RateLimitPolicies.Admin, context =>
            Partition(context, byUser: true, o => o.AdminPermitsPerMinute));
    }

    private static RateLimitPartition<string> Partition(HttpContext context, bool byUser, Func<SecurityOptions, int> permits)
    {
        var user = byUser && context.User.Identity?.IsAuthenticated == true ? context.User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        var key = user is not null ? "user:" + user : "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        var limit = permits(context.RequestServices.GetRequiredService<IOptions<SecurityOptions>>().Value);
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        });
    }
}
