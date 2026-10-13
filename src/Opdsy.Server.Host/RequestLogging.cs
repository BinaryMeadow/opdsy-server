using Serilog.AspNetCore;
using Serilog.Events;

namespace Opdsy.Server.Host;

internal static class RequestLogging
{
    public const string HostingDiagnosticsCategory = "Microsoft.AspNetCore.Hosting.Diagnostics";
    public const string RoutingCategory = "Microsoft.AspNetCore.Routing";
    public const string UnmatchedRoute = "(no matching route)";

    public static void Configure(RequestLoggingOptions options, Serilog.ILogger logger)
    {
        options.Logger = logger;
        options.IncludeQueryInRequestPath = false;
        options.GetMessageTemplateProperties = Properties;
    }

    public static string SafePath(HttpContext context) =>
        context.GetEndpoint() is RouteEndpoint { RoutePattern.RawText: { } pattern } ? pattern : UnmatchedRoute;

    private static IEnumerable<LogEventProperty> Properties(HttpContext context, string requestPath, double elapsed, int statusCode) =>
    [
        new("RequestMethod", new ScalarValue(context.Request.Method)),
        new("RequestPath", new ScalarValue(SafePath(context))),
        new("StatusCode", new ScalarValue(statusCode)),
        new("Elapsed", new ScalarValue(elapsed)),
    ];
}
