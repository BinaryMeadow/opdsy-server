using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace Opdsy.Server.Host.Web;

public static class AdminUi
{
    public const string BasePath = "/admin";
    private const string IndexFile = "index.html";

    public static string ResolveDirectory(ServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Path.GetFullPath(options.AdminUiDirectory ?? Path.Combine(AppContext.BaseDirectory, "wwwroot", "admin"));
    }

    public static WebApplication UseOpdsyStaticContent(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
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
        endpoints.MapGet("/", () => Results.Redirect(BasePath + "/")).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapMethods(BasePath, [HttpMethods.Get, HttpMethods.Head], (HttpContext context, IOptions<ServerOptions> options) =>
            context.Request.Path.Value?.EndsWith('/') == true ? Index(null, context, options) : Results.Redirect(BasePath + "/")).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapMethods(BasePath + "/{**path}", [HttpMethods.Get, HttpMethods.Head], Index).AllowAnonymous().ExcludeFromDescription();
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

    private static IResult Icon(HttpContext context)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "wwwroot", "branding");
        var svg = Path.Combine(directory, "icon.svg");
        var png = Path.Combine(directory, "icon.png");
        context.Response.Headers.CacheControl = "public, max-age=86400";
        return File.Exists(svg) ? Results.File(svg, "image/svg+xml")
            : File.Exists(png) ? Results.File(png, "image/png")
            : Results.NotFound();
    }
}
