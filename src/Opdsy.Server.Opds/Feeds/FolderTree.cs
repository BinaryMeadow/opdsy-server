using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;

namespace Opdsy.Server.Opds.Feeds;

internal sealed record FolderChild(string Name, string Path, int Count, string? First = null);

internal sealed record FolderFavouriteChild(int LibraryId, string Path, string Name, int Count, string? First = null);

internal static class FolderTree
{
    public const int MaximumPath = 1024;
    public const int MaximumFavourites = 500;

    public static string? Normalise(string? path)
    {
        var trimmed = (path ?? "").Trim('/');
        if (trimmed.Length == 0)
        {
            return "";
        }

        if (trimmed.Length > MaximumPath)
        {
            return null;
        }

        return trimmed.Split('/').Any(s => s.Length == 0 || s is "." or "..") ? null : trimmed;
    }

    public static IQueryable<Data.Entities.LibraryFile> Within(IQueryable<Data.Entities.LibraryFile> files, int libraryId, string folder)
    {
        var scoped = files.Where(f => f.LibraryId == libraryId && f.FolderPath != null);
        if (folder.Length == 0)
        {
            return scoped;
        }

        var prefix = folder + "/";
        return scoped.Where(f => f.FolderPath == folder || f.FolderPath!.StartsWith(prefix));
    }

    public static async Task<List<FolderFavouriteChild>> FavouritesAsync(CatalogueQueries queries, CancellationToken cancellationToken)
    {
        var userId = queries.Scope.UserId ?? 0;
        var ids = queries.Scope.LibraryIds;
        var rows = await queries.Db.FolderFavourites.AsNoTracking()
            .Where(f => f.UserId == userId && ids.Contains(f.LibraryId))
            .Select(f => new { f.LibraryId, f.Path, LibraryName = f.Library!.Name })
            .Take(MaximumFavourites)
            .ToListAsync(cancellationToken);
        var result = new List<FolderFavouriteChild>(rows.Count);
        foreach (var row in rows)
        {
            var files = Within(queries.VisibleFiles(), row.LibraryId, row.Path);
            var count = await files.Select(f => f.PublicationId).Distinct().CountAsync(cancellationToken);
            if (count > 0)
            {
                var name = row.Path.Length == 0 ? row.LibraryName : row.Path[(row.Path.LastIndexOf('/') + 1)..];
                var first = await files.Where(f => f.PublicationId != null).Select(f => f.RelativePath).OrderBy(p => EF.Functions.Collate(p, NaturalCollation.Name)).FirstOrDefaultAsync(cancellationToken);
                result.Add(new FolderFavouriteChild(row.LibraryId, row.Path, name, count, first));
            }
        }

        return [.. result.OrderBy(r => r.Name, NaturalCollation.Comparer).ThenBy(r => r.Path, StringComparer.Ordinal)];
    }

    public static async Task<List<FolderChild>?> ChildrenAsync(CatalogueQueries queries, int libraryId, string folder, CancellationToken cancellationToken)
    {
        var prefix = folder.Length == 0 ? "" : folder + "/";
        var rows = await Within(queries.VisibleFiles(), libraryId, folder)
            .GroupBy(f => f.FolderPath!)
            .Select(g => new { Path = g.Key, Count = g.Select(f => f.PublicationId).Distinct().Count(), First = g.Min(f => EF.Functions.Collate(f.RelativePath, NaturalCollation.Name)) })
            .ToListAsync(cancellationToken);
        var counts = folder.Length == 0
            ? rows
            : [.. rows.Where(r => string.Equals(r.Path, folder, StringComparison.Ordinal) || r.Path.StartsWith(prefix, StringComparison.Ordinal))];
        if (folder.Length > 0 && counts.Count == 0)
        {
            return null;
        }

        return [.. counts
            .Where(c => c.Path.Length > prefix.Length)
            .GroupBy(c => c.Path[prefix.Length..].Split('/')[0], StringComparer.Ordinal)
            .Select(g => new FolderChild(g.Key, prefix + g.Key, g.Sum(c => c.Count), g.Select(c => c.First).Min(NaturalCollation.Comparer)))
            .OrderBy(c => c.Name, NaturalCollation.Comparer)];
    }
}
