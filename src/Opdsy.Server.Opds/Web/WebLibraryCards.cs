using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Audiobooks;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Web;

internal sealed class WebLibraryCards(CatalogueQueries queries)
{
    public const string Root = "/api/library";
    private static readonly string[] CardImages = ["thumbnail-512", "thumbnail-256", "cover"];

    public async Task<List<WebCard>> CardsAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken)
    {
        var publications = await queries.LoadAsync(ids, cancellationToken);
        var progress = await ProgressAsync(ids, cancellationToken);
        var favourites = await FavouritesAsync(ids, cancellationToken);
        return [.. publications.Select(p => Card(p, progress.GetValueOrDefault(p.Id)) with { Favourite = favourites.Contains(p.Id) })];
    }

    public async Task<HashSet<int>> FavouritesAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId || ids.Count == 0)
        {
            return [];
        }

        var rows = await queries.Db.Favourites.AsNoTracking()
            .Where(f => f.UserId == userId && ids.Contains(f.PublicationId))
            .Select(f => f.PublicationId)
            .ToListAsync(cancellationToken);
        return [.. rows];
    }

    public async Task<Dictionary<int, WebProgress>> ProgressAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId || ids.Count == 0)
        {
            return [];
        }

        var rows = await queries.Db.ReadingProgress.AsNoTracking()
            .Where(r => r.UserId == userId && ids.Contains(r.PublicationId))
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.PublicationId, r => new WebProgress(r.Progression ?? 0, r.IsFinished, r.UpdatedAt));
    }

    public static WebCard Card(Publication publication, WebProgress? progress)
    {
        var files = publication.Files.Where(f => !f.IsMissing).ToList();
        return new WebCard(
            publication.Id,
            publication.Title,
            Authors(publication),
            publication.Series is { } series ? new WebNamed(series.Id, series.Name) : null,
            publication.SeriesPosition,
            [.. files.Select(f => f.MediaType).Distinct(StringComparer.Ordinal)],
            Kind(files),
            publication.Added,
            publication.Published,
            publication.Language,
            Cover(publication, CardImages),
            progress,
            publication.UnavailableSince is not null || files.Count == 0,
            Rating: publication.Rating is { } rating ? new WebRating(rating, publication.RatingCount, publication.RatingSource) : null);
    }

    public static string? Cover(Publication publication, string[] order)
    {
        var rel = order.FirstOrDefault(r => publication.Images.Any(i => i.Rel == r && i.Width > 0 && i.Height > 0));
        return rel is null ? null : $"{Root}/publications/{WebLibraryFilters.Number(publication.Id)}/images/{rel}?v={publication.Modified.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)}";
    }

    public static IReadOnlyList<WebPerson> Authors(Publication publication) =>
        [.. publication.Contributors.Where(c => c.Role == "author" && c.Contributor is not null).OrderBy(c => c.Position).Select(c => new WebPerson(c.ContributorId, c.Contributor!.Name))];

    public static string Kind(IReadOnlyCollection<LibraryFile> files)
    {
        if (files.Any(f => OpdsMediaTypes.IsAudio(f.MediaType)))
        {
            return "audiobook";
        }

        if (files.Any(f => OpdsMediaTypes.IsComic(f.MediaType)))
        {
            return "comic";
        }

        if (files.Any(f => OpdsMediaTypes.IsReflowable(f.MediaType, f.RelativePath)))
        {
            return "epub";
        }

        return files.Any(f => f.MediaType == OpdsMediaTypes.Pdf) ? "pdf" : "book";
    }

    public static bool CanPackage(IReadOnlyCollection<LibraryFile> files) => AudiobookManifests.CanPackage(AudiobookManifests.Tracks(files));

    public static WebReaders Readers(IReadOnlyCollection<LibraryFile> files)
    {
        var usable = files.Where(f => !f.IsMissing && f.Library is not { IsOffline: true }).ToList();
        return new WebReaders(
            usable.Any(f => OpdsMediaTypes.IsReflowable(f.MediaType, f.RelativePath)),
            usable.Any(f => OpdsMediaTypes.IsComic(f.MediaType)),
            usable.Any(f => f.MediaType == OpdsMediaTypes.Pdf),
            AudiobookManifests.Tracks(usable).Count > 0);
    }
}
