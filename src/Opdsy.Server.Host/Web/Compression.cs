using Microsoft.AspNetCore.ResponseCompression;

namespace Opdsy.Server.Host.Web;

public static class Compression
{
    private static readonly string[] Paths = [AdminUi.BasePath, "/branding", "/opds/v1.2"];

    private static readonly string[] MimeTypes =
    [
        "text/javascript",
        "application/javascript",
        "text/css",
        "image/svg+xml",
        "application/manifest+json",
        "application/atom+xml",
        "application/opensearchdescription+xml",
    ];

    public static IServiceCollection AddOpdsyCompression(this IServiceCollection services) =>
        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
            options.MimeTypes = MimeTypes;
        });

    public static WebApplication UseOpdsyCompression(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseWhen(context => IsCompressible(context.Request.Path), branch => branch.UseResponseCompression());
        return app;
    }

    public static bool IsCompressible(PathString path) =>
        Array.Exists(Paths, prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));
}
