using System.Security.Cryptography;
using Opdsy.Server.Opds.Web;

namespace Opdsy.Server.Host.Web;

public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public const string NonceItem = "opdsy.csp-nonce";

    public const string AdminPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data: blob:; media-src 'self' blob:; font-src 'self'; connect-src 'self'; " +
        "manifest-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    public const string DefaultPolicy = "default-src 'none'; img-src 'self'; style-src 'self'; sandbox; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var path = context.Request.Path;
        var policy = IsSpa(path) ? AdminPolicy
            : path.StartsWithSegments("/scalar", StringComparison.OrdinalIgnoreCase) ? ReferencePolicy(context)
            : DefaultPolicy;
        var adminSurface = IsAdminSurface(path);
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            var framed = context.Items[WebLibraryEndpoints.FramePolicyItem] as string;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = framed is null ? "DENY" : "SAMEORIGIN";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            if (adminSurface)
            {
                headers["Cross-Origin-Resource-Policy"] = "same-origin";
            }

            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
            headers.ContentSecurityPolicy = framed ?? policy;
            return Task.CompletedTask;
        });
        return next(context);
    }

    private static bool IsSpa(PathString path) =>
        path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments(WebLibraryGateMiddleware.UiPath, StringComparison.OrdinalIgnoreCase);

    private static bool IsAdminSurface(PathString path) =>
        IsSpa(path)
        || path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/scalar", StringComparison.OrdinalIgnoreCase);

    private static string ReferencePolicy(HttpContext context)
    {
        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        context.Items[NonceItem] = nonce;
        return $"default-src 'self'; script-src 'self' 'nonce-{nonce}'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; " +
            "connect-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";
    }
}
