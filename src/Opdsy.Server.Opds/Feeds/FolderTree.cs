using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;

namespace Opdsy.Server.Opds.Feeds;

internal sealed record FolderChild(string Name, string Path, int Count, string? First = null);

internal sealed record FolderFavouriteChild(int LibraryId, string Path, string Name, int Count, string? First = null);

internal static class FolderTree
{
    public const int MaximumPath = 1024;
    public const int MaximumFavourites = 500;
    public const int MaximumMatches = 100;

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
        if (await RowsAsync(queries, libraryId, folder, cancellationToken) is not { } rows)
        {
            return null;
        }

        var prefix = Prefix(folder);
        return [.. rows
            .Where(c => c.Path.Length > prefix.Length)
            .GroupBy(c => c.Path[prefix.Length..].Split('/')[0], StringComparer.Ordinal)
            .Select(g => new FolderChild(g.Key, prefix + g.Key, g.Sum(c => c.Count), g.Select(c => c.First).Min(NaturalCollation.Comparer)))
            .OrderBy(c => c.Name, NaturalCollation.Comparer)];
    }

    public static async Task<List<FolderChild>?> MatchingAsync(CatalogueQueries queries, int libraryId, string folder, IReadOnlyList<string> terms, CancellationToken cancellationToken)
    {
        if (await RowsAsync(queries, libraryId, folder, cancellationToken) is not { } rows)
        {
            return null;
        }

        var prefix = Prefix(folder);
        var descendants = new Dictionary<string, List<FolderRow>>(StringComparer.Ordinal);
        foreach (var row in rows.Where(r => r.Path.Length > prefix.Length))
        {
            var end = prefix.Length;
            do
            {
                end = row.Path.IndexOf('/', end + 1);
                var path = end < 0 ? row.Path : row.Path[..end];
                if (Matches(path[(path.LastIndexOf('/') + 1)..], terms))
                {
                    (descendants.TryGetValue(path, out var list) ? list : descendants[path] = []).Add(row);
                }
            }
            while (end >= 0);
        }

        return [.. descendants
            .Select(d => new FolderChild(d.Key[(d.Key.LastIndexOf('/') + 1)..], d.Key, d.Value.Sum(r => r.Count), d.Value.Select(r => r.First).Min(NaturalCollation.Comparer)))
            .OrderBy(c => c.Name, NaturalCollation.Comparer)
            .ThenBy(c => c.Path, NaturalCollation.Comparer)
            .Take(MaximumMatches)];
    }

    private static bool Matches(string name, IReadOnlyList<string> terms) =>
        terms.Count > 0 && terms.All(t => CultureInfo.InvariantCulture.CompareInfo.IndexOf(name, t, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);

    private static string Prefix(string folder) => folder.Length == 0 ? "" : folder + "/";

    private static async Task<List<FolderRow>?> RowsAsync(CatalogueQueries queries, int libraryId, string folder, CancellationToken cancellationToken)
    {
        var prefix = Prefix(folder);
        var rows = await Within(queries.VisibleFiles(), libraryId, folder)
            .GroupBy(f => f.FolderPath!)
            .Select(g => new FolderRow(g.Key, g.Select(f => f.PublicationId).Distinct().Count(), g.Min(f => EF.Functions.Collate(f.RelativePath, NaturalCollation.Name))))
            .ToListAsync(cancellationToken);
        var counts = folder.Length == 0
            ? rows
            : [.. rows.Where(r => string.Equals(r.Path, folder, StringComparison.Ordinal) || r.Path.StartsWith(prefix, StringComparison.Ordinal))];
        return folder.Length > 0 && counts.Count == 0 ? null : counts;
    }

    private sealed record FolderRow(string Path, int Count, string? First);
}
