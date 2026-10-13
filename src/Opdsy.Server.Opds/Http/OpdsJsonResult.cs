using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Opdsy.Server.Opds.Http;

internal sealed class OpdsJsonResult(byte[] body, string contentType, DateTimeOffset lastModified) : IResult
{
    public const string CacheControl = "private, no-cache";

    public string ContentType => contentType;

    public byte[] Body => body;

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var response = httpContext.Response;
        var etag = new EntityTagHeaderValue("\"" + WebEncoders.Base64UrlEncode(SHA256.HashData(body))[..27] + "\"");
        HttpCaching.Apply(response, etag, lastModified, CacheControl);
        if (HttpCaching.IsNotModified(httpContext.Request, etag, lastModified))
        {
            response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = contentType;
        response.ContentLength = body.Length;
        if (!HttpMethods.IsHead(httpContext.Request.Method))
        {
            await response.Body.WriteAsync(body, httpContext.RequestAborted);
        }
    }
}

internal static class HttpCaching
{
    public static DateTimeOffset Truncate(DateTimeOffset value) =>
        new(value.UtcTicks - (value.UtcTicks % TimeSpan.TicksPerSecond), TimeSpan.Zero);

    public static void Apply(HttpResponse response, EntityTagHeaderValue etag, DateTimeOffset lastModified, string cacheControl)
    {
        var headers = response.GetTypedHeaders();
        headers.ETag = etag;
        headers.LastModified = Truncate(lastModified);
        response.Headers.CacheControl = cacheControl;
        response.Headers.Vary = HeaderNames.Accept;
    }

    public static bool IsNotModified(HttpRequest request, EntityTagHeaderValue etag, DateTimeOffset lastModified)
    {
        var headers = request.GetTypedHeaders();
        var ifNoneMatch = headers.IfNoneMatch;
        if (ifNoneMatch.Count > 0)
        {
            return ifNoneMatch.Any(candidate => candidate.Equals(EntityTagHeaderValue.Any) || candidate.Compare(etag, useStrongComparison: false));
        }

        return headers.IfModifiedSince is { } since && Truncate(lastModified) <= since;
    }
}
