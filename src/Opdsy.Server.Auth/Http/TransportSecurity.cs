using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Opdsy.Server.Auth.Http;

public sealed class SecureTransportMetadata
{
    public static SecureTransportMetadata Instance { get; } = new();
}

internal sealed class TransportPolicy(IOptions<SecurityOptions> options)
{
    private readonly Lazy<IReadOnlyList<System.Net.IPNetwork>> localNetworks = new(() =>
        options.Value.LocalNetworks.Count == 0 ? NetworkRanges.DefaultLocalNetworks : NetworkRanges.ParseAll(options.Value.LocalNetworks));

    public bool IsAcceptable(HttpContext context) =>
        context.Request.IsHttps
        || (options.Value.AllowInsecureLocalHttp && NetworkRanges.Contains(localNetworks.Value, context.Connection.RemoteIpAddress));

    public bool AllowsPasswordless(HttpContext context) =>
        !context.Request.Headers.ContainsKey("X-Forwarded-For")
        && NetworkRanges.Contains(localNetworks.Value, context.Connection.RemoteIpAddress);
}

internal static class AuthProblems
{
    public const string HttpsRequiredTitle = "HTTPS required";
    public const string HttpsRequiredDetail = "Credentials are only accepted over HTTPS. Connect using https:// or ask the administrator to allow plain HTTP on the local network.";

    public static Task WriteAsync(HttpContext context, int status, string title, string detail) =>
        TypedResults.Problem(detail, statusCode: status, title: title).ExecuteAsync(context);

    public static Task HttpsRequiredAsync(HttpContext context) =>
        WriteAsync(context, StatusCodes.Status403Forbidden, HttpsRequiredTitle, HttpsRequiredDetail);

    public static Task TooManyRequestsAsync(HttpContext context, TimeSpan retryAfter, string detail)
    {
        context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        return WriteAsync(context, StatusCodes.Status429TooManyRequests, "Too many requests", detail);
    }
}

internal sealed partial class TransportSecurityMiddleware(RequestDelegate next, TransportPolicy policy, ILogger<TransportSecurityMiddleware> logger)
{
    public Task InvokeAsync(HttpContext context)
    {
        var requiresSecure = context.Request.Headers.Authorization.Count > 0
            || context.GetEndpoint()?.Metadata.GetMetadata<SecureTransportMetadata>() is not null;
        if (!requiresSecure || policy.IsAcceptable(context))
        {
            return next(context);
        }

        Refused(logger, context.Connection.RemoteIpAddress?.ToString());
        return AuthProblems.HttpsRequiredAsync(context);
    }

    [LoggerMessage(EventId = 3110, Level = LogLevel.Warning, Message = "Refused credentials sent over plain HTTP from {RemoteAddress}")]
    private static partial void Refused(ILogger logger, string? remoteAddress);
}
