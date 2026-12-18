using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Access;

namespace Opdsy.Server.Opds.Feeds;

internal sealed class CatalogueQueries(OpdsyDbContext db, CatalogueScope scope, CatalogueModifiedCache modified)
{
    private const string ModifiedSql =
        "SELECT MAX(v) AS Value FROM ("
        + "SELECT MAX(Modified) AS v FROM Publications "
        + "UNION ALL SELECT MAX(UnavailableSince) FROM Publications "
        + "UNION ALL SELECT MAX(CreatedAt) FROM Libraries "
        + "UNION ALL SELECT MAX(CompletedAt) FROM LibraryScans "
        + "UNION ALL SELECT MAX(MissingSince) FROM LibraryFiles "
        + "UNION ALL SELECT MAX(UpdatedAt) FROM ReadingProgress "
        + "UNION ALL SELECT MAX(UpdatedAt) FROM Collections)";

    public OpdsyDbContext Db => db;

    public CatalogueScope Scope => scope;

    public IQueryable<Library> Libraries()
    {
        var ids = scope.LibraryIds;
        return db.Libraries.AsNoTracking().Where(l => ids.Contains(l.Id));
    }

    public IQueryable<LibraryFile> VisibleFiles()
    {
        var ids = scope.LibraryIds;
        return db.LibraryFiles.Where(f => !f.IsMissing && ids.Contains(f.LibraryId));
    }

    public IQueryable<Publication> Visible()
    {
        var files = VisibleFiles();
        return db.Publications.AsNoTracking().Where(p => files.Any(f => f.PublicationId == p.Id));
    }

    public IQueryable<Publication> Reachable()
    {
        var ids = scope.LibraryIds;
        return db.Publications.AsNoTracking().Where(p => db.LibraryFiles.Any(f => f.PublicationId == p.Id && ids.Contains(f.LibraryId)));
    }

    public Task<bool> PublicationExistsAsync(int id, CancellationToken cancellationToken) =>
        db.LibraryFiles.AnyAsync(f => f.PublicationId == id, cancellationToken);

    public Task<bool> LibraryExistsAsync(int id, CancellationToken cancellationToken) =>
        db.Libraries.AnyAsync(l => l.Id == id, cancellationToken);

    public Task<DateTimeOffset> CatalogueModifiedAsync(CancellationToken cancellationToken) =>
        modified.GetAsync(LoadCatalogueModifiedAsync, cancellationToken);

    private async Task<DateTimeOffset> LoadCatalogueModifiedAsync(CancellationToken cancellationToken)
    {
        var values = await db.Database.SqlQueryRaw<string>(ModifiedSql).ToListAsync(cancellationToken);
        var raw = values.FirstOrDefault();
        return raw is not null && DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed.ToUniversalTime()
            : DateTimeOffset.UnixEpoch;
    }

    public static IQueryable<KeyedRow> ByTitle(IQueryable<Publication> publications) =>
        publications.Select(p => new KeyedRow { Id = p.Id, Key = EF.Functions.Collate(p.SortTitle ?? p.Title, NaturalCollation.Name) });

    public IQueryable<KeyedRow> ByAdded(IQueryable<Publication> publications) =>
        db.Database.SqlQuery<KeyedRow>($"SELECT Id, Added AS Key FROM Publications").Where(r => publications.Any(p => p.Id == r.Id));

    public IQueryable<KeyedRow> ByLastRead(IQueryable<Publication> publications)
    {
        var userId = scope.UserId ?? 0;
        return db.Database.SqlQuery<KeyedRow>($"SELECT PublicationId AS Id, UpdatedAt AS Key FROM ReadingProgress WHERE UserId = {userId}")
            .Where(r => publications.Any(p => p.Id == r.Id));
    }

    public IQueryable<Publication> InProgress()
    {
        var userId = scope.UserId ?? 0;
        var progress = db.ReadingProgress.Where(r => r.UserId == userId && !r.IsFinished);
        return Visible().Where(p => progress.Any(r => r.PublicationId == p.Id));
    }

    public IQueryable<Publication> Finished()
    {
        var userId = scope.UserId ?? 0;
        var progress = db.ReadingProgress.Where(r => r.UserId == userId && r.IsFinished);
        return Visible().Where(p => progress.Any(r => r.PublicationId == p.Id));
    }

    public IQueryable<KeyedRow> ByFavourited(IQueryable<Publication> publications)
    {
        var userId = scope.UserId ?? 0;
        return db.Database.SqlQuery<KeyedRow>($"SELECT PublicationId AS Id, AddedAt AS Key FROM Favourites WHERE UserId = {userId}")
            .Where(r => publications.Any(p => p.Id == r.Id));
    }

    public IQueryable<Publication> Favourites()
    {
        var userId = scope.UserId ?? 0;
        var favourites = db.Favourites.Where(f => f.UserId == userId);
        return Visible().Where(p => favourites.Any(f => f.PublicationId == p.Id));
    }

    public IQueryable<int> SearchMatches(string match) =>
        db.Database.SqlQuery<int>($"SELECT rowid AS Value FROM PublicationSearch WHERE PublicationSearch MATCH {match}");

    public Task<List<int>> RankedAsync(string match, IQueryable<Publication> publications, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<SearchHit>($"SELECT rowid AS Id, rank AS Rank FROM PublicationSearch WHERE PublicationSearch MATCH {match}")
            .Where(h => publications.Any(p => p.Id == h.Id))
            .OrderBy(h => h.Rank).ThenBy(h => h.Id)
            .Select(h => h.Id)
            .ToListAsync(cancellationToken);

    public IQueryable<LibraryFile> AuthorFiles()
    {
        var excluded = db.Libraries.Where(l => l.ExcludeFromAuthors).Select(l => l.Id);
        return VisibleFiles().Where(f => !excluded.Contains(f.LibraryId));
    }

    public IQueryable<Contributor> Authors()
    {
        var files = AuthorFiles();
        return db.Contributors.AsNoTracking().Where(c => c.Publications.Any(pc => pc.Role == "author" && files.Any(f => f.PublicationId == pc.PublicationId)));
    }

    public IQueryable<Contributor> Contributors()
    {
        var files = VisibleFiles();
        return db.Contributors.AsNoTracking().Where(c => c.Publications.Any(pc => files.Any(f => f.PublicationId == pc.PublicationId)));
    }

    public IQueryable<Series> AllSeries()
    {
        var files = VisibleFiles();
        return db.Series.AsNoTracking().Where(s => s.Publications.Any(p => files.Any(f => f.PublicationId == p.Id)));
    }

    public IQueryable<Collection> OwnCollections()
    {
        var userId = scope.UserId;
        return db.Collections.AsNoTracking().Where(c => userId != null && c.OwnerUserId == userId && c.DeletedAt == null);
    }

    public IQueryable<Collection> Collections()
    {
        var files = VisibleFiles();
        return OwnCollections().Where(c => c.Items.Any(i => files.Any(f => f.PublicationId == i.PublicationId)));
    }

    public IQueryable<Collection> ReachableCollections()
    {
        var files = VisibleFiles();
        return OwnCollections().Where(c => !c.Items.Any() || c.Items.Any(i => files.Any(f => f.PublicationId == i.PublicationId)));
    }

    public Task<List<int>> CollectionOrderAsync(int collectionId, IQueryable<Publication> publications, CancellationToken cancellationToken) =>
        db.CollectionItems.AsNoTracking()
            .Where(i => i.CollectionId == collectionId && publications.Any(p => p.Id == i.PublicationId))
            .OrderBy(i => i.Position).ThenBy(i => i.PublicationId)
            .Select(i => i.PublicationId)
            .ToListAsync(cancellationToken);

    public IQueryable<Tag> Tags()
    {
        var files = VisibleFiles();
        return db.Tags.AsNoTracking().Where(t => t.Publications.Any(p => files.Any(f => f.PublicationId == p.Id)));
    }

    public async Task<List<(string Code, int Count)>> LanguagesAsync(CancellationToken cancellationToken)
    {
        var rows = await Visible()
            .Where(p => p.Language != null && p.Language != string.Empty)
            .GroupBy(p => p.Language!)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => (r.Key, r.Count))];
    }

    public async Task<List<Publication>> LoadAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var libraries = scope.LibraryIds;
        var userId = scope.UserId;
        var loaded = await db.Publications.AsNoTracking().AsSplitQuery()
            .Include(p => p.Contributors).ThenInclude(c => c.Contributor)
            .Include(p => p.Tags)
            .Include(p => p.Series)
            .Include(p => p.Images)
            .Include(p => p.CollectionItems.Where(i => userId != null && i.Collection!.OwnerUserId == userId && i.Collection.DeletedAt == null)).ThenInclude(i => i.Collection)
            .Where(p => ids.Contains(p.Id))
            .ToListAsync(cancellationToken);
        var byId = loaded.ToDictionary(p => p.Id);
        var files = await db.LibraryFiles.AsNoTracking().Include(f => f.Library)
            .Where(f => f.PublicationId != null && ids.Contains(f.PublicationId.Value) && libraries.Contains(f.LibraryId))
            .OrderBy(f => f.Id)
            .ToListAsync(cancellationToken);
        foreach (var file in files)
        {
            byId[file.PublicationId!.Value].Files.Add(file);
        }

        return [.. ids.Where(byId.ContainsKey).Select(id => byId[id])];
    }

    public static async Task<List<int>> SeriesOrderAsync(IQueryable<Publication> publications, CancellationToken cancellationToken)
    {
        var rows = await publications
            .Select(p => new { p.Id, p.SeriesPosition, Key = p.SortTitle ?? p.Title })
            .ToListAsync(cancellationToken);
        return [.. rows
            .OrderBy(r => r.SeriesPosition is null)
            .ThenBy(r => r.SeriesPosition)
            .ThenBy(r => r.Key, NaturalCollation.Comparer)
            .ThenBy(r => r.Id)
            .Select(r => r.Id)];
    }
}

internal sealed class SearchHit
{
    public int Id { get; init; }
    public double Rank { get; init; }
}
