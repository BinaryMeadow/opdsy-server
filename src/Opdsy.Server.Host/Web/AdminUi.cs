using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Opdsy.Server.Auth.WebLibrary;

namespace Opdsy.Server.Host.Web;

public static class AdminUi
{
    public const string BasePath = "/admin";
    public const string LibraryPath = WebLibraryGateMiddleware.UiPath;
    private const string IndexFile = "index.html";

    public static string ResolveDirectory(ServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Path.GetFullPath(options.AdminUiDirectory ?? Path.Combine(AppContext.BaseDirectory, "wwwroot", "admin"));
    }

    public static WebApplication UseOpdsyStaticContent(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseOpdsyCompression();
        var branding = Path.Combine(AppContext.BaseDirectory, "wwwroot", "branding");
        if (Directory.Exists(branding))
        {
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(branding),
                RequestPath = "/branding",
                OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "public, max-age=86400",
            });
        }

        var directory = ResolveDirectory(app.Services.GetRequiredService<IOptions<ServerOptions>>().Value);
        if (Directory.Exists(directory))
        {
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(directory),
                RequestPath = BasePath,
                OnPrepareResponse = context => context.Context.Response.Headers.CacheControl =
                    context.Context.Request.Path.StartsWithSegments(BasePath + "/assets", StringComparison.Ordinal) ? "public, max-age=31536000, immutable" : "no-cache",
            });
        }

        return app;
    }

    public static IEndpointRouteBuilder MapOpdsyAdminUi(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapGet("/", async (WebLibraryState state, CancellationToken cancellationToken) =>
            Results.Redirect((await state.IsEnabledAsync(cancellationToken) ? LibraryPath : BasePath) + "/")).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapMethods(BasePath, [HttpMethods.Get, HttpMethods.Head], (HttpContext context, IOptions<ServerOptions> options) =>
            context.Request.Path.Value?.EndsWith('/') == true ? Index(null, context, options) : Results.Redirect(BasePath + "/")).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapMethods(BasePath + "/{**path}", [HttpMethods.Get, HttpMethods.Head], Index).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapMethods(LibraryPath, [HttpMethods.Get, HttpMethods.Head], (HttpContext context, IOptions<ServerOptions> options) =>
            context.Request.Path.Value?.EndsWith('/') == true ? Index(null, context, options) : Results.Redirect(LibraryPath + "/")).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapMethods(LibraryPath + "/{**path}", [HttpMethods.Get, HttpMethods.Head], Index).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapMethods("/branding/icon", [HttpMethods.Get, HttpMethods.Head], Icon).AllowAnonymous().ExcludeFromDescription();
        return endpoints;
    }

    private static IResult Index(string? path, HttpContext context, IOptions<ServerOptions> options)
    {
        var file = Path.Combine(ResolveDirectory(options.Value), IndexFile);
        if (Path.HasExtension(path) || !File.Exists(file))
        {
            return Results.NotFound();
        }

        context.Response.Headers.CacheControl = "no-cache";
        return Results.File(file, "text/html; charset=utf-8");
    }

    private static readonly (string FileName, string ContentType)[] IconCandidates =
    [
        ("icon.svg", "image/svg+xml"),
        ("logo.png", "image/png"),
        ("icon.png", "image/png"),
    ];

    public static (string Path, string ContentType)? ResolveIcon(string brandingDirectory)
    {
        ArgumentNullException.ThrowIfNull(brandingDirectory);
        foreach (var (fileName, contentType) in IconCandidates)
        {
            var path = Path.Combine(brandingDirectory, fileName);
            if (File.Exists(path))
            {
                return (path, contentType);
            }
        }

        return null;
    }

    private static IResult Icon(HttpContext context)
    {
        context.Response.Headers.CacheControl = "public, max-age=86400";
        return ResolveIcon(Path.Combine(AppContext.BaseDirectory, "wwwroot", "branding")) is { } icon
            ? Results.File(icon.Path, icon.ContentType)
            : Results.NotFound();
    }
}
