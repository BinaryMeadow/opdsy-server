using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using Opdsy.Server.Opds.Access;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Endpoints;

internal static class ResourceHandlers
{
    public const string DownloadCacheControl = "private, no-cache";
    public const string ImageCacheControl = "private, max-age=3600";

    private static readonly HashSet<string> ImageRels = new(StringComparer.Ordinal) { "cover", "thumbnail-256", "thumbnail-512" };

    public static async Task<IResult> DownloadAsync(HttpContext context, int id, int fileId, IPublicationFileResolver resolver, CatalogueScope scope, CancellationToken cancellationToken)
    {
        context.Response.Headers.Vary = HeaderNames.Accept;
        var file = await resolver.ResolveAsync(id, fileId, cancellationToken);
        if (file is not null && !scope.Permits(file.LibraryId))
        {
            return scope.Denied();
        }

        if (file is null && await resolver.FindReplacementAsync(id, fileId, cancellationToken) is { } replacement && scope.Permits(replacement.LibraryId))
        {
            return TypedResults.Redirect(ReplacementUrl(context.Request, replacement.FileId), permanent: true, preserveMethod: true);
        }

        if (file is null || !System.IO.File.Exists(file.FullPath))
        {
            return Problems.NotFound("The file is not available.");
        }

        if (!ContentNegotiation.Accepts(context.Request.Headers.Accept, file.MediaType))
        {
            return Problems.NotAcceptable(file.MediaType);
        }

        context.Response.Headers.CacheControl = DownloadCacheControl;
        return TypedResults.PhysicalFile(
            file.FullPath,
            file.MediaType,
            file.FileName,
            HttpCaching.Truncate(file.LastModified),
            DownloadTag(file),
            enableRangeProcessing: true);
    }

    private static string ReplacementUrl(HttpRequest request, int fileId)
    {
        var path = request.Path.Value ?? string.Empty;
        var stem = path[..(path.LastIndexOf('/') + 1)];
        return string.Concat(request.PathBase.Value, stem, fileId.ToString(CultureInfo.InvariantCulture), request.QueryString.Value);
    }

    public static async Task<IResult> ImageAsync(HttpContext context, int id, string rel, ICoverImageSource covers, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        context.Response.Headers.Vary = HeaderNames.Accept;
        if (!ImageRels.Contains(rel))
        {
            return Problems.NotFound("The image does not exist.");
        }

        var modified = await queries.Reachable().Where(p => p.Id == id).Select(p => (DateTimeOffset?)p.Modified).FirstOrDefaultAsync(cancellationToken);
        if (modified is null && await queries.PublicationExistsAsync(id, cancellationToken))
        {
            return queries.Scope.Denied();
        }

        var image = modified is null ? null : await covers.OpenAsync(id, rel, cancellationToken);
        if (image is null)
        {
            return Problems.NotFound("The image does not exist.");
        }

        if (!ContentNegotiation.Accepts(context.Request.Headers.Accept, image.MediaType))
        {
            return Problems.NotAcceptable(image.MediaType);
        }

        var lastModified = HttpCaching.Truncate(modified!.Value);
        var tag = new EntityTagHeaderValue("\"" + OpdsUrls.Number(id) + "-" + rel + "-" + lastModified.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) + "-" + Path.GetExtension(image.FullPath).TrimStart('.') + "\"");
        context.Response.Headers.CacheControl = ImageCacheControl;
        return TypedResults.PhysicalFile(image.FullPath, image.MediaType, lastModified: lastModified, entityTag: tag);
    }

    internal static EntityTagHeaderValue DownloadTag(ResolvedPublicationFile file)
    {
        var hash = file.ContentHash;
        if (string.IsNullOrEmpty(hash) || !hash.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            hash = file.Length.ToString(CultureInfo.InvariantCulture) + "-" + file.LastModified.UtcTicks.ToString(CultureInfo.InvariantCulture);
        }

        return new EntityTagHeaderValue("\"" + hash + "\"");
    }
}
