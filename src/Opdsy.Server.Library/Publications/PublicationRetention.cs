using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Library.Publications;

public static class PublicationRetention
{
    /// <summary>
    /// Publications that have lost every file and that no reader has progress, favourites, annotations or collection entries for.
    /// Publications with reader state are kept, hidden, so a later re-import can reattach to them.
    /// </summary>
    public static IQueryable<Publication> WithoutFilesOrUserState(this IQueryable<Publication> publications, OpdsyDbContext db)
    {
        ArgumentNullException.ThrowIfNull(publications);
        ArgumentNullException.ThrowIfNull(db);
        return publications.Where(p => !p.Files.Any()
            && !p.CollectionItems.Any()
            && !db.ReadingProgress.Any(r => r.PublicationId == p.Id)
            && !db.Favourites.Any(f => f.PublicationId == p.Id)
            && !db.Annotations.Any(a => a.PublicationId == p.Id));
    }
}
