using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;

namespace Opdsy.Server.Admin.Transfer;

public sealed record PublicationKey(string Library, string Path);

public sealed class PublicationLocator
{
    private readonly Dictionary<(string Library, string Path), int> byKey;
    private readonly Dictionary<int, PublicationKey> byPublication;

    private PublicationLocator(Dictionary<(string, string), int> byKey, Dictionary<int, PublicationKey> byPublication)
    {
        this.byKey = byKey;
        this.byPublication = byPublication;
    }

    public static async Task<PublicationLocator> LoadAsync(OpdsyDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var files = await db.LibraryFiles.AsNoTracking()
            .Where(f => f.PublicationId != null && !f.IsMissing)
            .Select(f => new { f.Id, f.Position, f.RelativePath, PublicationId = f.PublicationId!.Value, Library = f.Library!.Name })
            .ToListAsync(cancellationToken);
        var byKey = new Dictionary<(string, string), int>(KeyComparer.Instance);
        var byPublication = new Dictionary<int, PublicationKey>();
        foreach (var file in files.OrderBy(f => f.Position).ThenBy(f => f.Id))
        {
            byKey.TryAdd((file.Library, file.RelativePath), file.PublicationId);
            byPublication.TryAdd(file.PublicationId, new PublicationKey(file.Library, file.RelativePath));
        }

        return new PublicationLocator(byKey, byPublication);
    }

    public int? Find(string library, string path) => byKey.TryGetValue((library, path), out var id) ? id : null;

    public PublicationKey? KeyOf(int publicationId) => byPublication.GetValueOrDefault(publicationId);

    private sealed class KeyComparer : IEqualityComparer<(string Library, string Path)>
    {
        public static KeyComparer Instance { get; } = new();

        public bool Equals((string Library, string Path) x, (string Library, string Path) y) =>
            string.Equals(x.Library, y.Library, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Path, y.Path, StringComparison.Ordinal);

        public int GetHashCode((string Library, string Path) obj) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Library), StringComparer.Ordinal.GetHashCode(obj.Path));
    }
}
