using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Audiobooks;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Models;
using Opdsy.Server.Opds.Packaging;

namespace Opdsy.Server.Opds.Endpoints;

internal static class AudiobookHandlers
{
    private sealed record Loaded(Publication Publication, IReadOnlyList<AudiobookTrack> Tracks);

    private sealed record Sample(IReadOnlyList<AudiobookTrack> Tracks, AudiobookTrack? Boundary, AudioExcerptDescriptor? Excerpt, string? BoundaryPath);

    public static async Task<IResult> ManifestAsync(HttpContext context, int id, [FromServices] IAudiobookSource source, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        var (loaded, error) = await LoadAsync(id, queries, cancellationToken);
        if (loaded is null)
        {
            return error!;
        }

        var urls = new OpdsUrls(context.Request);
        var chapters = await source.ChaptersAsync(id, cancellationToken);
        var content = new AudiobookContent(t => urls.File(id, t.File.Id), t => t.Duration, chapters, Links(loaded.Publication, urls, urls.Audiobook(id)));
        return Serve(loaded.Publication, loaded.Tracks, content);
    }

    public static async Task<IResult> SampleAsync(HttpContext context, int id, [FromServices] IAudiobookSource source, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        var (loaded, error) = await LoadAsync(id, queries, cancellationToken);
        if (loaded is null)
        {
            return error!;
        }

        var sample = await SampleOfAsync(loaded.Tracks, source, cancellationToken);
        if (sample is null)
        {
            return NoSample();
        }

        var urls = new OpdsUrls(context.Request);
        var chapters = await source.ChaptersAsync(id, cancellationToken);
        var content = new AudiobookContent(
            t => t == sample.Boundary ? urls.AudiobookSampleTrack(id, t.Index) : urls.File(id, t.File.Id),
            t => t == sample.Boundary ? sample.Excerpt!.Duration : t.Duration,
            chapters,
            Links(loaded.Publication, urls, urls.AudiobookSample(id)));
        return Serve(loaded.Publication, sample.Tracks, content);
    }

    public static async Task<IResult> SampleTrackAsync(HttpContext context, int id, int index, [FromServices] IAudiobookSource source, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        context.Response.Headers.Vary = HeaderNames.Accept;
        var (loaded, error) = await LoadAsync(id, queries, cancellationToken);
        if (loaded is null)
        {
            return error!;
        }

        var boundary = AudiobookManifests.SampleBoundary(loaded.Tracks);
        if (boundary is null || boundary.Index != index || !AudiobookManifests.HasSample(loaded.Tracks))
        {
            return Problems.NotFound("The sample track does not exist.");
        }

        if (!ContentNegotiation.Accepts(context.Request.Headers.Accept, boundary.File.MediaType))
        {
            return Problems.NotAcceptable(boundary.File.MediaType);
        }

        var tag = SampleTag(boundary.File);
        var lastModified = HttpCaching.Truncate(boundary.File.LastModified);
        if (HttpCaching.IsNotModified(context.Request, tag, lastModified))
        {
            HttpCaching.Apply(context.Response, tag, lastModified, ResourceHandlers.DownloadCacheControl);
            return TypedResults.StatusCode(StatusCodes.Status304NotModified);
        }

        var sample = await SampleOfAsync(loaded.Tracks, source, cancellationToken);
        if (sample?.Excerpt is null)
        {
            return NoSample();
        }

        context.Response.Headers.CacheControl = ResourceHandlers.DownloadCacheControl;
        var stream = new SegmentedStream(sample.Excerpt.Spans.Select(s => new FileSegment(sample.BoundaryPath!, s.Offset, s.Length)));
        return TypedResults.Stream(stream, boundary.File.MediaType, lastModified: lastModified, entityTag: tag, enableRangeProcessing: true);
    }

    public static async Task<IResult> PackageAsync(HttpContext context, int id, [FromServices] IAudiobookSource source, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        var (loaded, error) = await LoadAsync(id, queries, cancellationToken);
        if (loaded is null)
        {
            return error!;
        }

        var package = await PackageOfAsync(context.Request, loaded, source, cancellationToken);
        if (package is null)
        {
            return Problems.Unavailable("The audiobook is being updated. Try again shortly.");
        }

        context.Response.Headers.CacheControl = ResourceHandlers.DownloadCacheControl;
        return TypedResults.Stream(
            new SegmentedStream(package.Layout.Segments),
            OpdsMediaTypes.AudiobookPackage,
            package.FileName,
            AudiobookManifests.Modified(loaded.Publication, loaded.Tracks),
            package.Tag,
            enableRangeProcessing: true);
    }

    private static async Task<AudiobookPackage?> PackageOfAsync(HttpRequest request, Loaded loaded, IAudiobookSource source, CancellationToken cancellationToken)
    {
        var ids = loaded.Tracks.Select(t => t.File.Id).ToList();
        var paths = await source.PathsAsync(ids, cancellationToken);
        if (loaded.Tracks.Any(t => !paths.TryGetValue(t.File.Id, out var path) || !Unchanged(path, t.File)))
        {
            return null;
        }

        var chapters = await source.ChaptersAsync(loaded.Publication.Id, cancellationToken);
        var package = AudiobookPackager.Build(loaded.Publication, loaded.Tracks, chapters, paths, new Dictionary<int, uint>(), ZipLimits.Standard);
        var lastModified = AudiobookManifests.Modified(loaded.Publication, loaded.Tracks);
        if (!HttpMethods.IsGet(request.Method) || HttpCaching.IsNotModified(request, package.Tag, lastModified))
        {
            return package;
        }

        var checksums = await source.ChecksumsAsync(ids, cancellationToken);
        return ids.TrueForAll(checksums.ContainsKey)
            ? AudiobookPackager.Build(loaded.Publication, loaded.Tracks, chapters, paths, checksums, ZipLimits.Standard)
            : null;
    }

    internal static EntityTagHeaderValue SampleTag(LibraryFile file)
    {
        var identity = (file.ContentHash ?? file.Length.ToString(CultureInfo.InvariantCulture) + "-" + file.LastModified.UtcTicks.ToString(CultureInfo.InvariantCulture))
            + "|sample|" + AudiobookManifests.SampleSeconds.ToString(CultureInfo.InvariantCulture);
        var hash = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..22];
        return new EntityTagHeaderValue("\"" + hash + "-sample\"");
    }

    private static OpdsJsonResult Serve(Publication publication, IReadOnlyList<AudiobookTrack> tracks, AudiobookContent content)
    {
        var manifest = AudiobookManifests.Build(publication, tracks, content);
        return new OpdsJsonResult(OpdsJsonContext.Serialise(manifest), OpdsMediaTypes.Audiobook, AudiobookManifests.Modified(publication, tracks));
    }

    private static List<OpdsLink> Links(Publication publication, OpdsUrls urls, string self)
    {
        var links = new List<OpdsLink>
        {
            new() { Href = self, Rel = "self", Type = OpdsMediaTypes.Audiobook },
            new() { Href = urls.Publication(publication.Id), Rel = "alternate", Type = OpdsMediaTypes.Publication },
        };
        var cover = publication.Images.FirstOrDefault(i => string.Equals(i.Rel, "cover", StringComparison.Ordinal) && i.Width > 0 && i.Height > 0);
        if (cover is not null)
        {
            links.Add(new OpdsLink { Href = urls.Image(publication.Id, cover.Rel, publication.Modified), Rel = "cover", Type = cover.MediaType, Width = cover.Width, Height = cover.Height });
        }

        return links;
    }

    private static async Task<Sample?> SampleOfAsync(IReadOnlyList<AudiobookTrack> tracks, IAudiobookSource source, CancellationToken cancellationToken)
    {
        if (!AudiobookManifests.HasSample(tracks))
        {
            return null;
        }

        var included = tracks.Where(t => t.Start < AudiobookManifests.SampleSeconds).ToList();
        var boundary = AudiobookManifests.SampleBoundary(tracks);
        if (boundary is null)
        {
            return new Sample(included, null, null, null);
        }

        var paths = await source.PathsAsync([boundary.File.Id], cancellationToken);
        if (!paths.TryGetValue(boundary.File.Id, out var path))
        {
            return null;
        }

        var excerpt = await source.ExcerptAsync(path, boundary.File.MediaType, AudiobookManifests.SampleSeconds - boundary.Start, cancellationToken);
        return excerpt is null || excerpt.Duration <= 0 ? null : new Sample(included, boundary, excerpt, path);
    }

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult NoSample() => Problems.NotFound("No sample is available for this audiobook.");

    private static bool Unchanged(string path, LibraryFile file)
    {
        var info = new FileInfo(path);
        return info.Exists && info.Length == file.Length;
    }

    private static async Task<(Loaded? Loaded, IResult? Error)> LoadAsync(int id, CatalogueQueries queries, CancellationToken cancellationToken)
    {
        var permitted = queries.Scope.LibraryIds;
        var publication = await queries.Db.Publications.AsNoTracking().AsSplitQuery()
            .Include(p => p.Contributors).ThenInclude(c => c.Contributor)
            .Include(p => p.Images)
            .Include(p => p.Files.Where(f => !f.IsMissing && permitted.Contains(f.LibraryId) && !f.Library!.IsOffline))
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        var tracks = publication is null ? [] : AudiobookManifests.Tracks(publication.Files);
        if (tracks.Count > 0)
        {
            return (new Loaded(publication!, tracks), null);
        }

        if (await queries.Reachable().AnyAsync(p => p.Id == id, cancellationToken) || !await queries.PublicationExistsAsync(id, cancellationToken))
        {
            return (null, Problems.NotFound("The publication is not an audiobook."));
        }

        return (null, queries.Scope.Denied());
    }
}
