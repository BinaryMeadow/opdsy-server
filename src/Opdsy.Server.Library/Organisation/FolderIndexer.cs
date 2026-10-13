using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Library.Organisation;

public static class FolderResolver
{
    public static string Resolve(LibraryOrganisation organisation, string relativePath, OrganisationFields fields)
    {
        ArgumentNullException.ThrowIfNull(organisation);
        ArgumentNullException.ThrowIfNull(relativePath);
        ArgumentNullException.ThrowIfNull(fields);
        var natural = NaturalFolder(relativePath);
        return organisation.Mode switch
        {
            OrganisationMode.Managed when organisation.Template is not null => string.Join('/', organisation.Template.ExpandFolders(fields)),
            OrganisationMode.Hybrid => organisation.Rules.FirstOrDefault(r => r.AppliesTo(AudiobookGrouper.DirectoryOf(relativePath), fields)) is { } rule
                ? rule.FolderFor(fields)
                : natural,
            _ => natural,
        };
    }

    public static string NaturalFolder(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        var directory = AudiobookGrouper.DirectoryOf(relativePath);
        return AudiobookGrouper.IsGroupedTrack(relativePath) ? AudiobookGrouper.DirectoryOf(directory) : directory;
    }
}

public sealed record FolderAssignment(int PublicationId, string RelativePath, string? Current, string Proposed, IReadOnlyList<int> FileIds);

public sealed class FolderIndexer(LibraryCatalogue catalogue)
{
    public async Task<int> RefreshAsync(OpdsyDbContext db, int libraryId, bool onlyUnindexed, int? publicationId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var assignments = await ComputeAsync(db, libraryId, catalogue.OrganisationOf(libraryId), onlyUnindexed, publicationId, cancellationToken);
        var updated = 0;
        foreach (var group in assignments.Where(a => a.Current != a.Proposed).GroupBy(a => a.Proposed, StringComparer.Ordinal))
        {
            var ids = group.SelectMany(a => a.FileIds).ToList();
            var folder = group.Key;
            updated += await db.LibraryFiles.Where(f => ids.Contains(f.Id)).ExecuteUpdateAsync(s => s.SetProperty(f => f.FolderPath, folder), cancellationToken);
        }

        return updated;
    }

    public static async Task<List<FolderAssignment>> ComputeAsync(OpdsyDbContext db, int libraryId, LibraryOrganisation organisation, bool onlyUnindexed, int? publicationId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(organisation);
        var files = db.LibraryFiles.AsNoTracking().Where(f => f.LibraryId == libraryId && f.PublicationId != null);
        if (publicationId is { } only)
        {
            files = files.Where(f => f.PublicationId == only);
        }

        if (onlyUnindexed)
        {
            var pending = db.LibraryFiles.Where(f => f.LibraryId == libraryId && f.FolderPath == null).Select(f => f.PublicationId);
            files = files.Where(f => pending.Contains(f.PublicationId));
        }

        var rows = await files
            .Select(f => new FileRow(f.Id, f.PublicationId!.Value, f.RelativePath, f.Position, f.IsMissing, f.FolderPath))
            .ToListAsync(cancellationToken);
        var groups = rows.GroupBy(r => r.PublicationId).ToList();
        var fields = organisation.Mode == OrganisationMode.Filesystem
            ? new Dictionary<int, OrganisationFields>()
            : await FieldsAsync(db, [.. groups.Select(g => g.Key)], cancellationToken);
        return [.. groups.Select(g => Assign(g, organisation, fields)).OrderBy(a => a.RelativePath, StringComparer.Ordinal)];
    }

    private static FolderAssignment Assign(IGrouping<int, FileRow> files, LibraryOrganisation organisation, Dictionary<int, OrganisationFields> fields)
    {
        var primary = files.OrderBy(f => f.IsMissing).ThenBy(f => f.Position).ThenBy(f => f.RelativePath, StringComparer.Ordinal).First();
        var publicationFields = fields.GetValueOrDefault(files.Key) ?? new OrganisationFields(null, null, null, null, null, null, []);
        publicationFields = publicationFields with { Format = OrganisationFields.FormatOf(primary.RelativePath) };
        var proposed = FolderResolver.Resolve(organisation, primary.RelativePath, publicationFields);
        var current = files.Select(f => f.FolderPath).Distinct().Count() == 1 ? primary.FolderPath : null;
        return new FolderAssignment(files.Key, primary.RelativePath, current, proposed, [.. files.Select(f => f.Id)]);
    }

    private static async Task<Dictionary<int, OrganisationFields>> FieldsAsync(OpdsyDbContext db, List<int> ids, CancellationToken cancellationToken)
    {
        var rows = await db.Publications.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new
            {
                p.Id,
                p.Title,
                Series = p.Series != null ? p.Series.Name : null,
                p.Language,
                p.Published,
                Author = p.Contributors.Where(c => c.Role == "author").OrderBy(c => c.Position).Select(c => c.Contributor!.Name).FirstOrDefault(),
                Tags = p.Tags.Select(t => t.Name).ToList(),
            })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Id, r => new OrganisationFields(r.Title, r.Author, r.Series, r.Language, r.Published?.Year, null, r.Tags));
    }

    private sealed record FileRow(int Id, int PublicationId, string RelativePath, int Position, bool IsMissing, string? FolderPath);
}
