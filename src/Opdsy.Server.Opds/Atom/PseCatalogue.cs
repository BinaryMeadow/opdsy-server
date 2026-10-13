using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Progress;

namespace Opdsy.Server.Opds.Atom;

internal sealed record PseStream(int Count, int? LastRead, DateTimeOffset? LastReadDate, DateTimeOffset? UpdatedAt);

internal sealed class PseCatalogue(CatalogueQueries queries)
{
    private static readonly string[] ComicTypes = [OpdsMediaTypes.ComicZip, OpdsMediaTypes.ComicRar, OpdsMediaTypes.Comic7z, OpdsMediaTypes.ComicTar];

    public async Task<IReadOnlyDictionary<int, PseStream>> LookupAsync(IReadOnlyCollection<int> publicationIds, CancellationToken cancellationToken)
    {
        if (publicationIds.Count == 0)
        {
            return new Dictionary<int, PseStream>();
        }

        var counts = await PageCountsAsync(publicationIds, cancellationToken);
        if (counts.Count == 0)
        {
            return new Dictionary<int, PseStream>();
        }

        var progress = await ProgressAsync(counts.Keys, cancellationToken);
        return counts.ToDictionary(c => c.Key, c => Stream(c.Value, progress.GetValueOrDefault(c.Key)));
    }

    private async Task<Dictionary<int, int>> PageCountsAsync(IReadOnlyCollection<int> publicationIds, CancellationToken cancellationToken)
    {
        var permitted = queries.Scope.LibraryIds;
        var db = queries.Db;
        var candidates = await db.LibraryFiles.AsNoTracking()
            .Where(f => f.PublicationId != null && publicationIds.Contains(f.PublicationId.Value) && !f.IsMissing
                && permitted.Contains(f.LibraryId) && !f.Library!.IsOffline && ComicTypes.Contains(f.MediaType))
            .Select(f => new Candidate(
                f.Id,
                f.PublicationId!.Value,
                f.Position,
                f.HasUndecodablePages,
                f.Publication!.NumberOfPages,
                db.PageEntries.Count(e => e.LibraryFileId == f.Id)))
            .ToListAsync(cancellationToken);
        return candidates
            .GroupBy(c => c.PublicationId)
            .Select(g => g.OrderBy(c => c.Position).ThenBy(c => c.Id).First())
            .Where(c => !c.HasUndecodablePages && c.PageCount > 0)
            .ToDictionary(c => c.PublicationId, c => c.PageCount);
    }

    private async Task<Dictionary<int, Progress>> ProgressAsync(IEnumerable<int> publicationIds, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is not { } userId)
        {
            return [];
        }

        var ids = publicationIds.ToList();
        var rows = await queries.Db.ReadingProgress.AsNoTracking()
            .Where(r => r.UserId == userId && ids.Contains(r.PublicationId))
            .Select(r => new Progress(r.PublicationId, r.Progression, r.Page, r.Modified, r.UpdatedAt))
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.PublicationId);
    }

    private static PseStream Stream(int count, Progress? progress)
    {
        if (progress is null)
        {
            return new PseStream(count, null, null, null);
        }

        var page = Math.Clamp(progress.Page ?? ProgressPosition.FromProgression(progress.Progression ?? 0, count), 1, count);
        return new PseStream(count, page, HttpCaching.Truncate(progress.Modified), progress.UpdatedAt);
    }

    private sealed record Candidate(int Id, int PublicationId, int Position, bool HasUndecodablePages, int? Declared, int Indexed)
    {
        public int PageCount => Indexed > 0 ? Indexed : Declared ?? 0;
    }

    private sealed record Progress(int PublicationId, double? Progression, int? Page, DateTimeOffset Modified, DateTimeOffset UpdatedAt);
}
