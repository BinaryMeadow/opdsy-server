using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Annotations;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Endpoints;

internal static class AnnotationHandlers
{
    public const string CollectionMediaType = "application/ld+json; profile=\"http://www.w3.org/ns/anno.jsonld\"";
    public const string SetMediaType = "application/rd-annotations+json";

    private static readonly string[] AcceptedContentTypes = ["application/ld+json", "application/json"];

    public static async Task<IResult> ListAsync(HttpContext context, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return TypedResults.Challenge();
        }

        var reachable = queries.Reachable().Select(p => p.Id);
        var rows = await queries.Db.Annotations
            .Where(a => a.UserId == userId && reachable.Contains(a.PublicationId))
            .OrderBy(a => a.Created)
            .Select(a => new { a.Document, a.Modified })
            .ToListAsync(cancellationToken);

        var url = context.Request.GetEncodedUrl();
        var body = Write(writer =>
        {
            writer.WriteStartArray("@context");
            writer.WriteStringValue(AnnotationValidator.Context);
            writer.WriteStringValue("http://www.w3.org/ns/ldp.jsonld");
            writer.WriteEndArray();
            writer.WriteString("id", url);
            writer.WriteStartArray("type");
            writer.WriteStringValue("BasicContainer");
            writer.WriteStringValue("AnnotationCollection");
            writer.WriteEndArray();
            writer.WriteNumber("total", rows.Count);
            writer.WriteStartObject("first");
            writer.WriteString("type", "AnnotationPage");
            writer.WriteNumber("startIndex", 0);
            WriteItems(writer, rows.Select(r => r.Document));
            writer.WriteEndObject();
        });
        return new OpdsJsonResult(body, CollectionMediaType, LastModified(rows.Select(r => r.Modified)));
    }

    public static async Task<IResult> PublicationAsync(HttpContext context, int id, CatalogueQueries queries, TimeProvider time, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return TypedResults.Challenge();
        }

        var publication = await queries.Reachable().Where(p => p.Id == id).Select(p => new { p.Identifier, p.Title }).FirstOrDefaultAsync(cancellationToken);
        if (publication is null)
        {
            return await queries.PublicationExistsAsync(id, cancellationToken)
                ? Problems.Forbidden("You do not have access to this publication.")
                : Problems.NotFound("The publication does not exist.");
        }

        var rows = await queries.Db.Annotations
            .Where(a => a.UserId == userId && a.PublicationId == id)
            .OrderBy(a => a.Created)
            .Select(a => new { a.Document, a.Modified })
            .ToListAsync(cancellationToken);

        var body = Write(writer =>
        {
            writer.WriteString("@context", AnnotationValidator.Context);
            writer.WriteString("id", context.Request.GetEncodedUrl());
            writer.WriteString("type", "AnnotationSet");
            writer.WriteStartObject("generator");
            writer.WriteString("id", "https://github.com/BinaryMeadow/opdsy-server");
            writer.WriteString("type", "Software");
            writer.WriteString("name", "OPDSy Server");
            writer.WriteEndObject();
            writer.WriteString("generated", AnnotationValidator.Format(time.GetUtcNow()));
            writer.WriteString("title", publication.Title);
            writer.WriteStartObject("about");
            writer.WriteStartArray("dc:identifier");
            writer.WriteStringValue(publication.Identifier);
            writer.WriteEndArray();
            writer.WriteString("dc:title", publication.Title);
            writer.WriteEndObject();
            WriteItems(writer, rows.Select(r => r.Document));
        });
        return new OpdsJsonResult(body, SetMediaType, LastModified(rows.Select(r => r.Modified)));
    }

    public static async Task<IResult> PutAsync(
        HttpContext context,
        Guid id,
        CatalogueQueries queries,
        TimeProvider time,
        IOptions<OpdsOptions> options,
        CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return TypedResults.Challenge();
        }

        if (!IsAcceptedContentType(context.Request.ContentType))
        {
            return UnsupportedMediaType();
        }

        var bytes = await RequestBodies.ReadAsync(context.Request, AnnotationValidator.MaximumBytes, cancellationToken);
        if (bytes is null)
        {
            return Problems.BadRequest($"The annotation must be at most {AnnotationValidator.MaximumBytes} bytes.");
        }

        if (AnnotationValidator.TryParse(bytes, id, out var document) is { } error)
        {
            return Problems.BadRequest(error);
        }

        if (document!.Modified > time.GetUtcNow() + options.Value.ProgressionClockSkew)
        {
            return Problems.BadRequest("modified is in the future. Check the device clock.");
        }

        var publicationId = await queries.Reachable().Where(p => p.Identifier == document.Scope).Select(p => (int?)p.Id).FirstOrDefaultAsync(cancellationToken);
        if (publicationId is null)
        {
            return await queries.Db.Publications.AnyAsync(p => p.Identifier == document.Scope, cancellationToken)
                ? Problems.Forbidden("You do not have access to this publication.")
                : Problems.BadRequest("target.scope does not match a publication on this server.");
        }

        var json = document.Json.ToJsonString();
        var existing = await queries.Db.Annotations.FirstOrDefaultAsync(a => a.UserId == userId && a.Id == document.Id, cancellationToken);
        if (existing is not null && existing.Modified > document.Modified)
        {
            return Stale();
        }

        if (existing is null)
        {
            queries.Db.Annotations.Add(new Annotation
            {
                UserId = userId,
                Id = document.Id,
                PublicationId = publicationId.Value,
                Motivation = document.Motivation,
                Created = document.Created,
                Modified = document.Modified,
                Document = json,
            });
        }
        else
        {
            existing.PublicationId = publicationId.Value;
            existing.Motivation = document.Motivation;
            existing.Created = document.Created;
            existing.Modified = document.Modified;
            existing.Document = json;
        }

        await queries.Db.SaveChangesAsync(cancellationToken);
        return new AnnotationWrittenResult(existing is null ? StatusCodes.Status201Created : StatusCodes.Status200OK, Encoding.UTF8.GetBytes(json));
    }

    public static async Task<IResult> DeleteAsync(Guid id, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return TypedResults.Challenge();
        }

        var key = AnnotationValidator.IdFor(id);
        await queries.Db.Annotations.Where(a => a.UserId == userId && a.Id == key).ExecuteDeleteAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static bool IsAcceptedContentType(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var parsed)
        && AcceptedContentTypes.Contains(parsed.MediaType.Value, StringComparer.OrdinalIgnoreCase)
        && (parsed.Charset.Length == 0 || string.Equals(parsed.Charset.Value, "utf-8", StringComparison.OrdinalIgnoreCase));

    private static ProblemHttpResult UnsupportedMediaType() =>
        TypedResults.Problem(
            "Send the annotation as application/ld+json or application/json.",
            statusCode: StatusCodes.Status415UnsupportedMediaType,
            title: "Unsupported media type");

    private static ProblemHttpResult Stale() =>
        TypedResults.Problem(
            "The stored annotation has a later modified date. Fetch it and merge before sending again.",
            statusCode: StatusCodes.Status409Conflict,
            title: "A more recent version of this annotation is already stored.");

    private static DateTimeOffset LastModified(IEnumerable<DateTimeOffset> values) =>
        values.DefaultIfEmpty(DateTimeOffset.UnixEpoch).Max();

    private static void WriteItems(Utf8JsonWriter writer, IEnumerable<string> documents)
    {
        writer.WriteStartArray("items");
        foreach (var document in documents)
        {
            writer.WriteRawValue(document, skipInputValidation: true);
        }

        writer.WriteEndArray();
    }

    private static byte[] Write(Action<Utf8JsonWriter> content)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            content(writer);
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }
}

internal sealed class AnnotationWrittenResult(int statusCode, byte[] body) : IResult
{
    public int StatusCode => statusCode;

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var response = httpContext.Response;
        response.StatusCode = statusCode;
        response.Headers.CacheControl = "no-store";
        response.ContentType = AnnotationHandlers.CollectionMediaType;
        response.ContentLength = body.Length;
        await response.Body.WriteAsync(body, httpContext.RequestAborted);
    }
}
