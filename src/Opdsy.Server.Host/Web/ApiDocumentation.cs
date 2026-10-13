using Opdsy.Server.Auth;
using Scalar.AspNetCore;

namespace Opdsy.Server.Host.Web;

public static class ApiDocumentation
{
    public static IServiceCollection AddOpdsyApiDocumentation(this IServiceCollection services) =>
        services.AddOpenApi(options => options.ShouldInclude = description =>
            description.RelativePath is { } path && path.StartsWith("api/", StringComparison.OrdinalIgnoreCase));

    public static IEndpointRouteBuilder MapOpdsyApiDocumentation(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapOpenApi().RequireAuthorization(AuthConstants.AdminPolicy);
        endpoints.MapScalarApiReference((options, context) =>
        {
            options.WithTitle("OPDSy Server admin API");
            options.DisableDefaultFonts();
            options.DisableTelemetry();
            options.DisableAgent();
            options.DisableMcp();
            options.HideClientButton();
            if (context.Items[SecurityHeadersMiddleware.NonceItem] is string nonce)
            {
                options.WithNonce(nonce);
            }
        }).RequireAuthorization(AuthConstants.AdminPolicy);
        return endpoints;
    }
}
