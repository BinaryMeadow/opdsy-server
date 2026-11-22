using Microsoft.EntityFrameworkCore;

namespace Opdsy.Server.Opds.Feeds;

internal sealed record FolderChild(string Name, string Path, int Count, string? First = null);

internal static class FolderTree
{
    public const int MaximumPath = 1024;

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

    public static async Task<List<FolderChild>?> ChildrenAsync(CatalogueQueries queries, int libraryId, string folder, CancellationToken cancellationToken)
    {
        var prefix = folder.Length == 0 ? "" : folder + "/";
        var rows = await Within(queries.VisibleFiles(), libraryId, folder)
            .GroupBy(f => f.FolderPath!)
            .Select(g => new { Path = g.Key, Count = g.Select(f => f.PublicationId).Distinct().Count(), First = g.Min(f => f.RelativePath) })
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
            .Select(g => new FolderChild(g.Key, prefix + g.Key, g.Sum(c => c.Count), g.Select(c => c.First).Min(StringComparer.Ordinal)))
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Name, StringComparer.Ordinal)];
    }
}
