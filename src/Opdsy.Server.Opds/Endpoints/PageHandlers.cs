using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Models;

namespace Opdsy.Server.Opds.Endpoints;

internal static class PageHandlers
{
    public const int SamplePages = 10;
    public const string PageCacheControl = "private, max-age=3600";
    public const string MaxWidthParameter = "maxWidth";

    private static readonly string[] PagedTypes =
    [
        OpdsMediaTypes.ComicZip, OpdsMediaTypes.ComicRar, OpdsMediaTypes.Comic7z, OpdsMediaTypes.ComicTar, OpdsMediaTypes.Pdf,
    ];

    public static Task<IResult> ManifestAsync(HttpContext context, int id, IPublicationPageSource pages, CatalogueQueries queries, CancellationToken cancellationToken) =>
        DivinaAsync(context, id, sample: false, pages, queries, cancellationToken);

    public static Task<IResult> SampleAsync(HttpContext context, int id, IPublicationPageSource pages, CatalogueQueries queries, CancellationToken cancellationToken) =>
        DivinaAsync(context, id, sample: true, pages, queries, cancellationToken);

    private static readonly string[] StreamTypes = ["image/jpeg", "image/png", "image/gif"];

    public static Task<IResult> PageAsync(HttpContext context, int id, int index, IPublicationPageSource pages, CatalogueQueries queries, CancellationToken cancellationToken) =>
        ServeAsync(context, id, index, compatible: false, pages, queries, cancellationToken);

    public static Task<IResult> StreamPageAsync(HttpContext context, int id, int pageNumber, IPublicationPageSource pages, CatalogueQueries queries, CancellationToken cancellationToken) =>
        ServeAsync(context, id, pageNumber, compatible: true, pages, queries, cancellationToken);

    internal static bool IsStreamType(string? mediaType) => mediaType is not null && Array.IndexOf(StreamTypes, mediaType) >= 0;

    private static async Task<IResult> ServeAsync(HttpContext context, int id, int index, bool compatible, IPublicationPageSource pages, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        if (!TryReadWidth(context.Request.Query, out var maxWidth))
        {
            return Problems.BadRequest("maxWidth must be a positive whole number.");
        }

        var (file, error) = await ResolveAsync(id, queries, cancellationToken);
        if (file is null)
        {
            return error!;
        }

        if (index < 0 || (compatible && (!OpdsMediaTypes.IsComic(file.MediaType) || file.HasUndecodablePages)))
        {
            return Problems.NotFound("The page does not exist.");
        }

        var width = maxWidth is { } requested ? pages.NormaliseWidth(requested) : (int?)null;
        var tag = PageTag(file, index, width, compatible);
        var lastModified = HttpCaching.Truncate(file.LastModified);
        if (HttpCaching.IsNotModified(context.Request, tag, lastModified))
        {
            HttpCaching.Apply(context.Response, tag, lastModified, PageCacheControl);
            return TypedResults.StatusCode(StatusCodes.Status304NotModified);
        }

        var image = compatible
            ? await pages.GetCompatibleAsync(file.Id, index, width, cancellationToken)
            : await pages.GetAsync(file.Id, index, width, cancellationToken);
        if (image is null)
        {
            return Problems.NotFound("The page does not exist.");
        }

        return await RespondAsync(context, image, compatible, tag, lastModified);
    }

    private static async Task<IResult> RespondAsync(HttpContext context, PageImage image, bool compatible, EntityTagHeaderValue tag, DateTimeOffset lastModified)
    {
        if ((compatible && !IsStreamType(image.MediaType)) || !ContentNegotiation.Accepts(context.Request.Headers.Accept, image.MediaType))
        {
            if (image.Content is not null)
            {
                await image.Content.DisposeAsync();
            }

            return Problems.NotAcceptable(image.MediaType);
        }

        context.Response.Headers.CacheControl = PageCacheControl;
        return image.Content is { } content
            ? TypedResults.File(content, image.MediaType, lastModified: lastModified, entityTag: tag, enableRangeProcessing: true)
            : TypedResults.File(image.Data, image.MediaType, lastModified: lastModified, entityTag: tag, enableRangeProcessing: true);
    }

    internal static EntityTagHeaderValue PageTag(LibraryFile file, int index, int? width, bool compatible = false)
    {
        var identity = file.ContentHash ?? file.Length.ToString(CultureInfo.InvariantCulture) + "-" + file.LastModified.UtcTicks.ToString(CultureInfo.InvariantCulture);
        var hash = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..22];
        var suffix = width is { } w ? "w" + w.ToString(CultureInfo.InvariantCulture) : "o";
        suffix = compatible ? suffix + "c" : suffix;
        return new EntityTagHeaderValue("\"" + hash + "-" + index.ToString(CultureInfo.InvariantCulture) + "-" + suffix + "\"");
    }

    private static bool TryReadWidth(IQueryCollection query, out int? width)
    {
        width = null;
        if (!query.TryGetValue(MaxWidthParameter, out var values))
        {
            return true;
        }

        if (values.Count != 1 || !int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed < 1)
        {
            return false;
        }

        width = parsed;
        return true;
    }

    private static async Task<IResult> DivinaAsync(HttpContext context, int id, bool sample, IPublicationPageSource pages, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        var (file, error) = await ResolveAsync(id, queries, cancellationToken);
        if (file is null)
        {
            return error!;
        }

        var listed = await pages.ListAsync(file.Id, cancellationToken);
        if (listed is null || listed.Count == 0)
        {
            return Problems.NotFound("The pages of this publication cannot be read.");
        }

        var urls = new OpdsUrls(context.Request);
        var publication = file.Publication!;
        var included = sample ? listed.Take(SamplePages).ToList() : listed;
        var manifest = new DivinaManifest
        {
            Metadata = new DivinaMetadata
            {
                Type = "http://schema.org/ComicStory",
                Identifier = publication.Identifier,
                Title = publication.Title,
                ConformsTo = OpdsMediaTypes.DivinaProfile,
                Modified = HttpCaching.Truncate(Max(publication.Modified, file.LastModified)),
                Language = PublicationMapper.NormaliseLanguage(publication.Language),
                ReadingProgression = publication.ReadingProgression,
                NumberOfPages = included.Count,
            },
            Links =
            [
                new OpdsLink { Href = sample ? urls.DivinaSample(id) : urls.Divina(id), Rel = "self", Type = OpdsMediaTypes.Divina },
                new OpdsLink { Href = urls.Publication(id), Rel = "alternate", Type = OpdsMediaTypes.Publication },
            ],
            ReadingOrder = [.. included.Select((p, i) => new OpdsLink
            {
                Href = urls.Page(id, i),
                Type = p.MediaType,
                Width = p.Width is > 0 ? p.Width : null,
                Height = p.Height is > 0 ? p.Height : null,
            })],
        };
        return new OpdsJsonResult(OpdsJsonContext.Serialise(manifest), OpdsMediaTypes.Divina, Max(publication.Modified, file.LastModified));
    }

    private static DateTimeOffset Max(DateTimeOffset left, DateTimeOffset right) => left >= right ? left : right;

    private static async Task<(LibraryFile? File, IResult? Error)> ResolveAsync(int id, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        var permitted = queries.Scope.LibraryIds;
        var candidates = await queries.Db.LibraryFiles.AsNoTracking()
            .Include(f => f.Publication)
            .Where(f => f.PublicationId == id && !f.IsMissing && permitted.Contains(f.LibraryId) && !f.Library!.IsOffline && PagedTypes.Contains(f.MediaType))
            .ToListAsync(cancellationToken);
        var file = candidates
            .OrderBy(f => OpdsMediaTypes.IsComic(f.MediaType) ? 0 : 1)
            .ThenBy(f => f.Position)
            .ThenBy(f => f.Id)
            .FirstOrDefault();
        if (file is not null)
        {
            return (file, null);
        }

        if (await queries.Reachable().AnyAsync(p => p.Id == id, cancellationToken) || !await queries.PublicationExistsAsync(id, cancellationToken))
        {
            return (null, Problems.NotFound("The publication has no pages."));
        }

        return (null, queries.Scope.Denied());
    }
}
