using Opdsy.Server.Auth.WebLibrary;

namespace Opdsy.Server.Host.Web;

public sealed class WebLibraryGateMiddleware(RequestDelegate next, WebLibraryState state)
{
    public const string UiPath = "/library";
    public const string ApiPath = "/api/library";

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (IsLibraryPath(context.Request.Path) && !await state.IsEnabledAsync(context.RequestAborted))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await next(context);
    }

    public static bool IsLibraryPath(PathString path) =>
        path.StartsWithSegments(UiPath, StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments(ApiPath, StringComparison.OrdinalIgnoreCase);
}
