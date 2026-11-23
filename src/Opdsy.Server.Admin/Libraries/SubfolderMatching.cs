using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Admin.Libraries;

public static class SubfolderMatching
{
    public static IQueryable<Publication> Matchable(this IQueryable<Publication> publications, IReadOnlyCollection<int> skippedLibraries)
    {
        ArgumentNullException.ThrowIfNull(publications);
        ArgumentNullException.ThrowIfNull(skippedLibraries);
        if (skippedLibraries.Count == 0)
        {
            return publications;
        }

        var skipped = skippedLibraries.ToList();
        return publications.Where(p => p.Files.Any(f => !f.IsMissing && (!skipped.Contains(f.LibraryId) || !f.RelativePath.Contains('/'))));
    }
}
