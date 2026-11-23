using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Progress;

namespace Opdsy.Server.Opds.Endpoints;

internal static class ProgressionHandlers
{
    private static readonly string[] AcceptedContentTypes = [OpdsMediaTypes.Progression, "application/json"];

    public static async Task<IResult> GetAsync(int id, CatalogueQueries queries, ProgressionStore store, CancellationToken cancellationToken)
    {
        var target = await ResolveAsync(id, queries, cancellationToken);
        if (target.Error is not null)
        {
            return target.Error;
        }

        var progress = await store.GetAsync(target.UserId, id, cancellationToken);
        return progress?.Document is { } document
            ? new OpdsJsonResult(System.Text.Encoding.UTF8.GetBytes(document), OpdsMediaTypes.Progression, progress.UpdatedAt)
            : new EmptyProgressionResult();
    }

    public static async Task<IResult> DeleteAsync(int id, CatalogueQueries queries, ProgressionStore store, CancellationToken cancellationToken)
    {
        var target = await ResolveAsync(id, queries, cancellationToken);
        if (target.Error is not null)
        {
            return target.Error;
        }

        await store.DeleteAsync(target.UserId, id, cancellationToken);
        return TypedResults.NoContent();
    }

    public static async Task<IResult> PutAsync(
        HttpContext context,
        int id,
        CatalogueQueries queries,
        ProgressionStore store,
        TimeProvider time,
        IOptions<OpdsOptions> options,
        CancellationToken cancellationToken)
    {
        var target = await ResolveAsync(id, queries, cancellationToken);
        if (target.Error is not null)
        {
            return target.Error;
        }

        if (!IsAcceptedContentType(context.Request.ContentType))
        {
            return ProgressionProblems.UnsupportedMediaType();
        }

        var body = await ReadBodyAsync(context.Request, cancellationToken);
        if (body is null)
        {
            return ProgressionProblems.InvalidPayload($"The body must be at most {ProgressionValidator.MaximumBytes} bytes.");
        }

        if (ProgressionValidator.TryParse(body, out var document) is { } error)
        {
            return ProgressionProblems.InvalidPayload(error);
        }

        if (document!.Modified > time.GetUtcNow() + options.Value.ProgressionClockSkew)
        {
            return ProgressionProblems.InvalidPayload("modified is in the future. Check the device clock.");
        }

        var pageCount = await store.PageCountAsync(id, target.NumberOfPages, cancellationToken);
        var page = ProgressPosition.Page(id, document.Progression, pageCount, document.References);
        return await store.SaveAsync(target.UserId, id, document, page, cancellationToken) switch
        {
            ProgressionWrite.Stale => ProgressionProblems.Stale(),
            ProgressionWrite.Created => new ProgressionWrittenResult(StatusCodes.Status201Created, document.Json),
            _ => new ProgressionWrittenResult(StatusCodes.Status200OK, document.Json),
        };
    }

    internal static bool IsAcceptedContentType(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var parsed)
        && AcceptedContentTypes.Contains(parsed.MediaType.Value, StringComparer.OrdinalIgnoreCase)
        && (parsed.Charset.Length == 0 || string.Equals(parsed.Charset.Value, "utf-8", StringComparison.OrdinalIgnoreCase));

    private static async Task<ProgressionTarget> ResolveAsync(int id, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return new ProgressionTarget(0, null, TypedResults.Challenge());
        }

        var reachable = await queries.Reachable().Where(p => p.Id == id).Select(p => new { p.NumberOfPages }).FirstOrDefaultAsync(cancellationToken);
        if (reachable is not null)
        {
            return new ProgressionTarget(userId, reachable.NumberOfPages, null);
        }

        return new ProgressionTarget(0, null, await queries.PublicationExistsAsync(id, cancellationToken)
            ? ProgressionProblems.IncorrectUser()
            : Problems.NotFound("The publication does not exist."));
    }

    private static async Task<byte[]?> ReadBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength > ProgressionValidator.MaximumBytes)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > ProgressionValidator.MaximumBytes)
            {
                return null;
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        return buffer.ToArray();
    }

    private sealed record ProgressionTarget(int UserId, int? NumberOfPages, IResult? Error);
}

internal sealed class EmptyProgressionResult : IResult
{
    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var response = httpContext.Response;
        response.StatusCode = StatusCodes.Status200OK;
        response.Headers.CacheControl = OpdsJsonResult.CacheControl;
        response.Headers.Vary = HeaderNames.Accept;
        response.ContentLength = 0;
        return Task.CompletedTask;
    }
}

internal sealed class ProgressionWrittenResult(int statusCode, byte[] body) : IResult
{
    public int StatusCode => statusCode;

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var response = httpContext.Response;
        response.StatusCode = statusCode;
        response.Headers.CacheControl = "no-store";
        response.ContentType = OpdsMediaTypes.Progression;
        response.ContentLength = body.Length;
        await response.Body.WriteAsync(body, httpContext.RequestAborted);
    }
}
