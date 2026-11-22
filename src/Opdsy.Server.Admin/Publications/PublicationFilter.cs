using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Admin.OnlineMetadata;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Admin.Publications;

public static class PublicationFilter
{
    public static IQueryable<Publication> Apply(OpdsyDbContext db, PublicationListQuery request)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(request);
        var publications = db.Publications.AsNoTracking();
        if (Pattern(request.Query) is { } query)
        {
            publications = publications.Where(p => EF.Functions.Like(p.Title, query, "\\")
                || p.Contributors.Any(c => EF.Functions.Like(c.Contributor!.Name, query, "\\")));
        }

        if (Pattern(request.Author) is { } author)
        {
            publications = publications.Where(p => p.Contributors.Any(c => c.Role == Metadata.ContributorRoles.Author && EF.Functions.Like(c.Contributor!.Name, author, "\\")));
        }

        if (Pattern(request.Series) is { } series)
        {
            publications = publications.Where(p => p.Series != null && EF.Functions.Like(p.Series.Name, series, "\\"));
        }

        if (request.LibraryId is { } library)
        {
            publications = publications.Where(p => p.Files.Any(f => f.LibraryId == library));
        }

        return request.Status switch
        {
            PublicationListStatus.Suggested => publications.Where(p => db.MetadataSuggestions.Any(m => m.PublicationId == p.Id && m.Status == SuggestionStatus.Pending)),
            PublicationListStatus.Edited => publications.Where(p => p.MetadataOverride != null),
            PublicationListStatus.NotEdited => publications.Where(p => p.MetadataOverride == null),
            PublicationListStatus.Unavailable => publications.Where(p => p.UnavailableSince != null),
            _ => publications,
        };
    }

    public static IQueryable<Publication> Sort(OpdsyDbContext db, IQueryable<Publication> publications, string? sort)
    {
        ArgumentNullException.ThrowIfNull(db);
        return sort switch
        {
            PublicationListSort.TitleDescending => publications.OrderByDescending(p => p.SortTitle ?? p.Title).ThenByDescending(p => p.Id),
            PublicationListSort.Author => publications
                .OrderBy(p => p.Contributors.Where(c => c.Role == Metadata.ContributorRoles.Author).OrderBy(c => c.Position).Select(c => c.Contributor!.SortAs ?? c.Contributor.Name).FirstOrDefault() == null)
                .ThenBy(p => p.Contributors.Where(c => c.Role == Metadata.ContributorRoles.Author).OrderBy(c => c.Position).Select(c => c.Contributor!.SortAs ?? c.Contributor.Name).FirstOrDefault())
                .ThenBy(p => p.SortTitle ?? p.Title).ThenBy(p => p.Id),
            PublicationListSort.Added => NewestFirst(publications, db.Database.SqlQuery<SortKey>($"SELECT Id, Added AS Key FROM Publications")),
            PublicationListSort.Modified => NewestFirst(publications, db.Database.SqlQuery<SortKey>($"SELECT Id, Modified AS Key FROM Publications")),
            _ => publications.OrderBy(p => p.SortTitle ?? p.Title).ThenBy(p => p.Id),
        };
    }

    private static string? Pattern(string? value) => string.IsNullOrWhiteSpace(value)
        ? null
        : "%" + value.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";

    private static IQueryable<Publication> NewestFirst(IQueryable<Publication> publications, IQueryable<SortKey> keys) =>
        publications.OrderByDescending(p => keys.Where(k => k.Id == p.Id).Select(k => k.Key).FirstOrDefault()).ThenByDescending(p => p.Id);

    private sealed class SortKey
    {
        public int Id { get; init; }
        public string Key { get; init; } = string.Empty;
    }
}
