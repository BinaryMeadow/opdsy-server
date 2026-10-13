using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Auth.Http;

namespace Opdsy.Server.Auth.Sessions;

internal sealed partial class AntiforgeryMiddleware(RequestDelegate next, IAntiforgery antiforgery, TransportPolicy transport, ILogger<AntiforgeryMiddleware> logger)
{
    public const string FailureTitle = "Antiforgery token missing or invalid";
    public const string FailureDetail = "Fetch a token from /api/antiforgery and send it in the X-CSRF-TOKEN header with every state-changing request.";

    public static bool RequiresValidation(HttpRequest request) =>
        !(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method) || HttpMethods.IsTrace(request.Method))
        && request.Path.StartsWithSegments(AuthConstants.ApiPrefix, StringComparison.OrdinalIgnoreCase);

    public async Task InvokeAsync(HttpContext context)
    {
        if (!RequiresValidation(context.Request))
        {
            await next(context);
            return;
        }

        if (!transport.IsAcceptable(context))
        {
            await AuthProblems.HttpsRequiredAsync(context);
            return;
        }

        if (!await antiforgery.IsRequestValidAsync(context))
        {
            Rejected(logger, context.Request.Method, context.Request.Path.Value);
            await AuthProblems.WriteAsync(context, StatusCodes.Status400BadRequest, FailureTitle, FailureDetail);
            return;
        }

        await next(context);
    }

    [LoggerMessage(EventId = 3120, Level = LogLevel.Warning, Message = "Rejected {Method} {Path} without a valid antiforgery token")]
    private static partial void Rejected(ILogger logger, string method, string? path);
}
