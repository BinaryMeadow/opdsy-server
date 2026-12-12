using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Opdsy.Server.Opds.Audiobooks;
using Opdsy.Server.Opds.Endpoints;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Web;

internal static class WebAudiobookEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/publications/{id:int}/audiobook", AudiobookAsync);
        group.MapGet("/publications/{id:int}/audiobook/package", AudiobookHandlers.PackageAsync);
    }

    private static async Task<IResult> AudiobookAsync(int id, CatalogueQueries queries, WebLibraryService service, [FromServices] IAudiobookSource source, CancellationToken cancellationToken)
    {
        var publication = (await queries.LoadAsync([id], cancellationToken)).FirstOrDefault();
        var tracks = publication is null ? [] : AudiobookManifests.Tracks(publication.Files);
        if (tracks.Count == 0)
        {
            return await service.ExistsElsewhereAsync(id, cancellationToken) ? queries.Scope.Denied() : Problems.NotFound("The publication is not an audiobook.");
        }

        var chapters = await source.ChaptersAsync(id, cancellationToken);
        return Results.Ok(new WebAudiobook(
            tracks.Sum(t => t.Duration),
            [.. tracks.Select(t => new WebTrack(t.Index, t.File.Id, t.File.MediaType, t.File.TrackTitle, t.Duration, t.Start))],
            [.. chapters.Select(c => new WebChapter(c.Title, c.Start))]));
    }
}
