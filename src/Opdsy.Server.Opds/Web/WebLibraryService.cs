using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;

namespace Opdsy.Server.Opds.Web;

internal sealed class WebLibraryService(CatalogueQueries queries, WebLibraryCards cards, WebLibraryFilters filters)
{
    private const int ShelfSize = 12;
    private const int FacetSize = 50;
    private const int SeriesLimit = 500;
    private const int WordsPerPage = 250;
    private static readonly FacetPage FirstFacetPage = new(0, FacetSize);
    private static readonly string[] DetailImages = ["cover", "thumbnail-512", "thumbnail-256"];
    private static readonly string[] SmallImages = ["thumbnail-256", "thumbnail-512", "cover"];

    public async Task<WebHome> HomeAsync(CancellationToken cancellationToken)
    {
        var shelves = new List<WebShelf>();
        var folders = new List<WebFavouriteFolder>();
        var reading = queries.InProgress();
        var readingIds = await new KeyedQuerySource(queries.ByLastRead(reading), descending: true).OffsetAsync(0, ShelfSize, cancellationToken);
        if (readingIds.Count > 0)
        {
            shelves.Add(new WebShelf("continue", "Continue reading", null, await reading.CountAsync(cancellationToken), await cards.CardsAsync(readingIds, cancellationToken)));
        }

        if (queries.Scope.UserId is not null)
        {
            var favourites = queries.Favourites();
            var favouriteIds = await new KeyedQuerySource(queries.ByFavourited(favourites), descending: true).OffsetAsync(0, ShelfSize, cancellationToken);
            folders.AddRange(await FavouriteFoldersAsync(cancellationToken));
            if (favouriteIds.Count > 0 || folders.Count > 0)
            {
                shelves.Add(new WebShelf("favourites", "Favourites", null, await favourites.CountAsync(cancellationToken), await cards.CardsAsync(favouriteIds, cancellationToken)));
            }
        }

        var visible = queries.Visible();
        var recent = await new KeyedQuerySource(queries.ByAdded(visible), descending: true).OffsetAsync(0, ShelfSize, cancellationToken);
        if (recent.Count > 0)
        {
            shelves.Add(new WebShelf("recent", "Recently added", null, await visible.CountAsync(cancellationToken), await cards.CardsAsync(recent, cancellationToken)));
        }

        foreach (var library in await queries.Libraries().OrderBy(l => l.Position).ThenBy(l => l.Name).Select(l => new { l.Id, l.Name }).ToListAsync(cancellationToken))
        {
            var files = queries.VisibleFiles().Where(f => f.LibraryId == library.Id);
            var inLibrary = visible.Where(p => files.Any(f => f.PublicationId == p.Id));
            var ids = await new KeyedQuerySource(queries.ByAdded(inLibrary), descending: true).OffsetAsync(0, ShelfSize, cancellationToken);
            if (ids.Count > 0)
            {
                shelves.Add(new WebShelf("library", library.Name, library.Id, await inLibrary.CountAsync(cancellationToken), await cards.CardsAsync(ids, cancellationToken)));
            }
        }

        return new WebHome(shelves, folders);
    }

    private async Task<List<WebFavouriteFolder>> FavouriteFoldersAsync(CancellationToken cancellationToken)
    {
        var favourites = await FolderTree.FavouritesAsync(queries, cancellationToken);
        var covers = new Dictionary<(int, string), string?>();
        foreach (var group in favourites.Where(f => f.First is not null).GroupBy(f => f.LibraryId))
        {
            var children = group.Select(f => new FolderChild(f.Name, f.Path, f.Count, f.First)).ToList();
            foreach (var (path, cover) in await FolderCoversAsync(group.Key, children, cancellationToken))
            {
                covers[(group.Key, path)] = cover;
            }
        }

        var read = new HashSet<(int, string)>();
        foreach (var favourite in favourites)
        {
            if (!await Unread(FolderTree.Within(queries.VisibleFiles(), favourite.LibraryId, favourite.Path)).AnyAsync(cancellationToken))
            {
                read.Add((favourite.LibraryId, favourite.Path));
            }
        }

        return [.. favourites.Select(f => new WebFavouriteFolder(f.LibraryId, f.Path, f.Name, f.Count, f.First is null ? null : covers.GetValueOrDefault((f.LibraryId, f.First)), read.Contains((f.LibraryId, f.Path))))];
    }

    private IQueryable<LibraryFile> Unread(IQueryable<LibraryFile> files)
    {
        var userId = queries.Scope.UserId ?? 0;
        var finished = queries.Db.ReadingProgress.Where(r => r.UserId == userId && r.IsFinished);
        return files.Where(f => f.PublicationId != null && !finished.Any(r => r.PublicationId == f.PublicationId));
    }

    private async Task<HashSet<string>> ReadFoldersAsync(int libraryId, string folder, List<FolderChild> children, CancellationToken cancellationToken)
    {
        var read = new HashSet<string>(StringComparer.Ordinal);
        if (queries.Scope.UserId is null || children.Count == 0)
        {
            return read;
        }

        var unread = await Unread(FolderTree.Within(queries.VisibleFiles(), libraryId, folder))
            .Select(f => f.FolderPath!).Distinct().ToListAsync(cancellationToken);
        foreach (var child in children.Where(c => c.Count > 0))
        {
            var prefix = child.Path + "/";
            if (!unread.Any(p => string.Equals(p, child.Path, StringComparison.Ordinal) || p.StartsWith(prefix, StringComparison.Ordinal)))
            {
                read.Add(child.Path);
            }
        }

        return read;
    }

    public async Task<List<WebLibrarySummary>> LibrariesAsync(CancellationToken cancellationToken)
    {
        var files = queries.VisibleFiles();
        var rows = await queries.Libraries()
            .OrderBy(l => l.Position).ThenBy(l => l.Name)
            .Select(l => new { l.Id, l.Name, l.Kind, l.OrganisationMode, Count = files.Where(f => f.LibraryId == l.Id && f.PublicationId != null).Select(f => f.PublicationId).Distinct().Count() })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => new WebLibrarySummary(r.Id, r.Name, r.Count, r.Kind, r.OrganisationMode))];
    }

    public async Task<IResult> FoldersAsync(int libraryId, string? path, string? q, CancellationToken cancellationToken)
    {
        if (!await queries.Libraries().AnyAsync(l => l.Id == libraryId, cancellationToken))
        {
            return await queries.LibraryExistsAsync(libraryId, cancellationToken) ? queries.Scope.Denied() : Problems.NotFound("The library does not exist.");
        }

        var searching = !string.IsNullOrWhiteSpace(q);
        var terms = searching ? SearchExpression.Terms(q) : [];
        if (q?.Length > SearchExpression.MaximumLength || terms.Count > SearchExpression.MaximumTerms)
        {
            return Problems.BadRequest($"q must be at most {SearchExpression.MaximumLength.ToString(CultureInfo.InvariantCulture)} characters and {SearchExpression.MaximumTerms.ToString(CultureInfo.InvariantCulture)} terms.");
        }

        var folder = FolderTree.Normalise(path);
        var children = folder is null ? null
            : searching ? await FolderTree.MatchingAsync(queries, libraryId, folder, terms, cancellationToken)
            : await FolderTree.ChildrenAsync(queries, libraryId, folder, cancellationToken);
        if (folder is null || children is null)
        {
            return Problems.NotFound("The folder does not exist.");
        }

        var covers = await FolderCoversAsync(libraryId, children, cancellationToken);
        var read = await ReadFoldersAsync(libraryId, folder, children, cancellationToken);
        bool? favourite = null;
        var favourites = new HashSet<string>(StringComparer.Ordinal);
        if (queries.Scope.UserId is { } userId)
        {
            var paths = children.Select(c => c.Path).Append(folder).ToList();
            favourites.UnionWith(await queries.Db.FolderFavourites.AsNoTracking()
                .Where(f => f.UserId == userId && f.LibraryId == libraryId && paths.Contains(f.Path))
                .Select(f => f.Path)
                .ToListAsync(cancellationToken));
            favourite = favourites.Contains(folder);
        }

        return Results.Ok(new WebFolders(libraryId, folder, [.. children.Select(c => new WebFolder(c.Name, c.Path, c.Count, c.First is null ? null : covers.GetValueOrDefault(c.First), favourites.Contains(c.Path), read.Contains(c.Path)))], favourite));
    }

    private async Task<Dictionary<string, string?>> FolderCoversAsync(int libraryId, List<FolderChild> children, CancellationToken cancellationToken)
    {
        var paths = children.Where(c => c.First is not null).Select(c => c.First!).Distinct(StringComparer.Ordinal).ToList();
        if (paths.Count == 0)
        {
            return new Dictionary<string, string?>(StringComparer.Ordinal);
        }

        var files = await queries.VisibleFiles()
            .Where(f => f.LibraryId == libraryId && f.PublicationId != null && paths.Contains(f.RelativePath))
            .Select(f => new { f.RelativePath, PublicationId = f.PublicationId!.Value })
            .ToListAsync(cancellationToken);
        var ids = files.Select(f => f.PublicationId).Distinct().ToList();
        var publications = await queries.Db.Publications.AsNoTracking().Include(p => p.Images)
            .Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);
        return files.GroupBy(f => f.RelativePath, StringComparer.Ordinal).ToDictionary(
            g => g.Key,
            g => publications.TryGetValue(g.First().PublicationId, out var publication) ? WebLibraryCards.Cover(publication, SmallImages) : null,
            StringComparer.Ordinal);
    }

    public async Task<WebPage<WebCard>> PublicationsAsync(WebFilter filter, CancellationToken cancellationToken)
    {
        var page = await filters.OrderAsync(filters.Apply(filter), filter, cancellationToken);
        return new WebPage<WebCard>(page.Total, page.Skip, page.Take, await cards.CardsAsync(page.Items, cancellationToken));
    }

    public async Task<WebFacets> FacetsAsync(WebFilter filter, CancellationToken cancellationToken)
    {
        var source = filters.Apply(filter);
        var files = queries.VisibleFiles().Where(f => source.Any(p => p.Id == f.PublicationId));
        var selected = filter.Query.Library;
        var libraries = await queries.Libraries()
            .Select(l => new { l.Id, l.Name, l.Position, Count = files.Where(f => f.LibraryId == l.Id).Select(f => f.PublicationId).Distinct().Count() })
            .Where(r => r.Count > 0 || r.Id == selected).OrderBy(r => r.Position).ThenBy(r => r.Name).ToListAsync(cancellationToken);
        var formats = await files.GroupBy(f => f.MediaType)
            .Select(g => new { g.Key, Count = g.Select(f => f.PublicationId).Distinct().Count() })
            .OrderByDescending(r => r.Count).ToListAsync(cancellationToken);
        var authors = await AuthorFacetAsync(source, null, FirstFacetPage, cancellationToken);
        var series = await SeriesFacetAsync(source, null, FirstFacetPage, cancellationToken);
        var tags = await TagFacetAsync(source, null, FirstFacetPage, cancellationToken);
        var languages = await source.Where(p => p.Language != null && p.Language != string.Empty)
            .GroupBy(p => p.Language!).Select(g => new { g.Key, Count = g.Count() })
            .OrderByDescending(r => r.Count).ToListAsync(cancellationToken);
        return new WebFacets(
            [.. libraries.Select(r => new WebFacetValue(WebLibraryFilters.Number(r.Id), r.Name, r.Count))],
            [.. formats.Select(r => new WebFacetValue(r.Key, r.Key, r.Count))],
            authors,
            series,
            tags,
            [.. languages.Select(r => new WebFacetValue(r.Key, r.Key, r.Count))]);
    }

    public async Task<IReadOnlyList<WebFacetValue>?> FacetSearchAsync(WebFilter filter, string kind, string? term, CancellationToken cancellationToken)
    {
        var source = filters.Apply(filter);
        var pattern = string.IsNullOrWhiteSpace(term) ? null : "%" + WebLibraryFilters.EscapeLike(term.Trim()) + "%";
        var page = new FacetPage(filter.Query.Skip ?? 0, filter.Query.Take ?? FacetSize);
        return kind switch
        {
            "author" => await AuthorFacetAsync(source, pattern, page, cancellationToken),
            "series" => await SeriesFacetAsync(source, pattern, page, cancellationToken),
            "tag" => await TagFacetAsync(source, pattern, page, cancellationToken),
            _ => null,
        };
    }

    private Task<List<WebFacetValue>> AuthorFacetAsync(IQueryable<Publication> source, string? pattern, FacetPage page, CancellationToken cancellationToken)
    {
        var rows = queries.Db.Contributors.AsNoTracking();
        if (pattern is not null)
        {
            rows = rows.Where(c => EF.Functions.Like(c.Name, pattern, "\\"));
        }

        return TopAsync(rows.Select(c => new FacetRow { Id = c.Id, Name = c.Name, Count = c.Publications.Count(pc => pc.Role == "author" && source.Any(p => p.Id == pc.PublicationId)) }), page, cancellationToken);
    }

    private Task<List<WebFacetValue>> SeriesFacetAsync(IQueryable<Publication> source, string? pattern, FacetPage page, CancellationToken cancellationToken)
    {
        var rows = queries.Db.Series.AsNoTracking();
        if (pattern is not null)
        {
            rows = rows.Where(s => EF.Functions.Like(s.Name, pattern, "\\"));
        }

        return TopAsync(rows.Select(s => new FacetRow { Id = s.Id, Name = s.Name, Count = s.Publications.Count(p => source.Any(v => v.Id == p.Id)) }), page, cancellationToken);
    }

    private Task<List<WebFacetValue>> TagFacetAsync(IQueryable<Publication> source, string? pattern, FacetPage page, CancellationToken cancellationToken)
    {
        var rows = queries.Db.Tags.AsNoTracking();
        if (pattern is not null)
        {
            rows = rows.Where(t => EF.Functions.Like(t.Name, pattern, "\\"));
        }

        return TopAsync(rows.Select(t => new FacetRow { Id = t.Id, Name = t.Name, Count = t.Publications.Count(p => source.Any(v => v.Id == p.Id)) }), page, cancellationToken);
    }

    private static async Task<List<WebFacetValue>> TopAsync(IQueryable<FacetRow> rows, FacetPage page, CancellationToken cancellationToken)
    {
        var top = await rows.Where(r => r.Count > 0)
            .OrderByDescending(r => r.Count).ThenBy(r => r.Name).ThenBy(r => r.Id)
            .Skip(page.Skip).Take(page.Take).ToListAsync(cancellationToken);
        return [.. top.Select(r => new WebFacetValue(WebLibraryFilters.Number(r.Id), r.Name, r.Count))];
    }

    private readonly record struct FacetPage(int Skip, int Take);

    private sealed class FacetRow
    {
        public int Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public int Count { get; init; }
    }

    public async Task<WebPublicationDetail?> DetailAsync(int id, CancellationToken cancellationToken)
    {
        if (!await queries.Reachable().AnyAsync(p => p.Id == id, cancellationToken))
        {
            return null;
        }

        var publication = (await queries.LoadAsync([id], cancellationToken)).Single();
        var progress = await cards.ProgressAsync([id], cancellationToken);
        var preview = WebLibraryCards.Card(publication, progress.GetValueOrDefault(id));
        var files = publication.Files.Where(f => !f.IsMissing).ToList();
        var favourite = queries.Scope.UserId is { } userId
            && await queries.Db.Favourites.AnyAsync(f => f.UserId == userId && f.PublicationId == id, cancellationToken);
        var card = preview with { Cover = WebLibraryCards.Cover(publication, DetailImages), Favourite = favourite };
        return new WebPublicationDetail(
            card,
            publication.Subtitle,
            publication.Description,
            publication.Publisher,
            publication.NumberOfPages,
            EstimatedPages(publication),
            publication.Duration,
            publication.ReadingProgression,
            [.. publication.Contributors.Where(c => c.Contributor is not null).OrderBy(c => c.Role == "author" ? 0 : 1).ThenBy(c => c.Position)
                .Select(c => new WebContributor(c.ContributorId, c.Contributor!.Name, c.Role))],
            [.. publication.Tags.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).Select(t => new WebNamed(t.Id, t.Name))],
            [.. files.OrderBy(f => f.Position).ThenBy(f => f.Id).Select(File)],
            [.. publication.CollectionItems.Where(i => i.Collection is not null).OrderBy(i => i.Collection!.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(i => new WebNamed(i.CollectionId, i.Collection!.Name))],
            await SeriesItemsAsync(publication.SeriesId, cancellationToken),
            WebLibraryCards.Readers(files),
            preview.Cover == card.Cover ? null : preview.Cover,
            favourite,
            publication.Identifier,
            WebLibraryCards.CanPackage(files));
    }

    private static int? EstimatedPages(Publication publication) =>
        publication.NumberOfPages is > 0 || publication.WordCount is not > 0
            ? null
            : (int)Math.Ceiling(publication.WordCount.Value / (double)WordsPerPage);

    private static WebFile File(LibraryFile file) =>
        new(file.Id, file.MediaType, Path.GetFileName(file.RelativePath), file.Length, file.LibraryId, file.Library?.Name ?? string.Empty, file.Duration, file.TrackTitle, file.RelativePath);

    private async Task<IReadOnlyList<WebCard>> SeriesItemsAsync(int? seriesId, CancellationToken cancellationToken)
    {
        if (seriesId is not { } id)
        {
            return [];
        }

        var ids = await CatalogueQueries.SeriesOrderAsync(queries.Visible().Where(p => p.SeriesId == id), cancellationToken);
        return await cards.CardsAsync([.. ids.Take(SeriesLimit)], cancellationToken);
    }

    public async Task<WebSeries?> SeriesAsync(int id, int skip, int? take, CancellationToken cancellationToken)
    {
        var series = await queries.AllSeries().Where(s => s.Id == id).Select(s => new { s.Id, s.Name }).FirstOrDefaultAsync(cancellationToken);
        if (series is null)
        {
            return null;
        }

        var ids = await CatalogueQueries.SeriesOrderAsync(queries.Visible().Where(p => p.SeriesId == id), cancellationToken);
        return new WebSeries(series.Id, series.Name, ids.Count, await cards.CardsAsync([.. ids.Skip(skip).Take(take ?? SeriesLimit)], cancellationToken));
    }

    public async Task<WebAuthor?> AuthorAsync(int id, int skip, int take, CancellationToken cancellationToken)
    {
        var author = await queries.Contributors().Where(c => c.Id == id).Select(c => new { c.Id, c.Name, c.SortAs, c.Biography, c.PhotoMediaType }).FirstOrDefaultAsync(cancellationToken);
        if (author is null)
        {
            return null;
        }

        var source = queries.Visible().Where(p => p.Contributors.Any(c => c.ContributorId == id));
        var keyed = new KeyedQuerySource(CatalogueQueries.ByTitle(source));
        var total = await keyed.CountAsync(cancellationToken);
        var ids = await keyed.OffsetAsync(skip, take, cancellationToken);
        var photo = author.PhotoMediaType is null ? null : $"{WebLibraryCards.Root}/authors/{author.Id}/photo";
        return new WebAuthor(author.Id, author.Name, author.SortAs, author.Biography, photo, total, await cards.CardsAsync(ids, cancellationToken));
    }

    public Task<bool> AuthorVisibleAsync(int id, CancellationToken cancellationToken) =>
        queries.Contributors().AnyAsync(c => c.Id == id, cancellationToken);

    public async Task<List<WebCollectionSummary>> CollectionsAsync(CancellationToken cancellationToken)
    {
        var files = queries.VisibleFiles();
        var rows = await queries.Collections()
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.Description,
                c.UpdatedAt,
                Count = c.Items.Count(i => files.Any(f => f.PublicationId == i.PublicationId)),
                First = c.Items.Where(i => files.Any(f => f.PublicationId == i.PublicationId)).OrderBy(i => i.Position).Select(i => (int?)i.PublicationId).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var firstIds = rows.Where(r => r.First is not null).Select(r => r.First!.Value).Distinct().ToList();
        var images = await queries.Db.Images.AsNoTracking().Where(i => firstIds.Contains(i.PublicationId)).ToListAsync(cancellationToken);
        return [.. rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).Select(r => new WebCollectionSummary(
            r.Id, r.Name, r.Description, r.Count, r.First, CoverOf(r.First, images), r.UpdatedAt))];
    }

    private static string? CoverOf(int? publicationId, List<Image> images)
    {
        if (publicationId is not { } id)
        {
            return null;
        }

        var publication = new Publication { Id = id, Identifier = string.Empty, Title = string.Empty };
        foreach (var image in images.Where(i => i.PublicationId == id))
        {
            publication.Images.Add(image);
        }

        return WebLibraryCards.Cover(publication, SmallImages);
    }

    public async Task<WebCollectionDetail?> CollectionAsync(int id, int skip, int take, CancellationToken cancellationToken)
    {
        var collection = await queries.ReachableCollections().Where(c => c.Id == id).Select(c => new { c.Id, c.Name, c.Description, c.UpdatedAt }).FirstOrDefaultAsync(cancellationToken);
        if (collection is null)
        {
            return null;
        }

        var ids = await queries.CollectionOrderAsync(id, queries.Visible(), cancellationToken);
        return new WebCollectionDetail(collection.Id, collection.Name, collection.Description, collection.UpdatedAt, ids.Count, await cards.CardsAsync([.. ids.Skip(skip).Take(take)], cancellationToken));
    }

    public async Task<LibraryFile?> FirstFileAsync(int id, Func<LibraryFile, bool> predicate, CancellationToken cancellationToken)
    {
        var permitted = queries.Scope.LibraryIds;
        var candidates = await queries.Db.LibraryFiles.AsNoTracking()
            .Include(f => f.Publication)
            .Where(f => f.PublicationId == id && !f.IsMissing && permitted.Contains(f.LibraryId) && !f.Library!.IsOffline)
            .ToListAsync(cancellationToken);
        return candidates.Where(predicate)
            .OrderBy(f => OpdsMediaTypes.IsComic(f.MediaType) ? 0 : 1)
            .ThenBy(f => f.Position).ThenBy(f => f.Id)
            .FirstOrDefault();
    }

    public async Task<bool> ExistsElsewhereAsync(int id, CancellationToken cancellationToken) =>
        !await queries.Reachable().AnyAsync(p => p.Id == id, cancellationToken) && await queries.PublicationExistsAsync(id, cancellationToken);
}
