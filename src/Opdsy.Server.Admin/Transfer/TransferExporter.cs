using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Admin.Updates;
using Opdsy.Server.Auth.Transfer;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Publications;

namespace Opdsy.Server.Admin.Transfer;

public sealed class TransferExporter(OpdsyDbContext db, UserTransfer users, MetadataOverrideService metadata, LibraryDefinitionStore definitions, UpdateChecker version, TimeProvider time)
{
    public async Task<TransferContents> ExportAsync(CancellationToken cancellationToken)
    {
        var locator = await PublicationLocator.LoadAsync(db, cancellationToken);
        return new TransferContents(
            new TransferManifest(TransferArchive.Format, TransferArchive.Version, time.GetUtcNow(), version.CurrentVersion),
            await ConfigurationAsync(cancellationToken),
            await users.ExportAsync(cancellationToken),
            await MetadataAsync(locator, cancellationToken),
            await ProgressAsync(locator, null, cancellationToken))
        {
            Favourites = await FavouritesAsync(locator, cancellationToken),
            Annotations = await TransferAnnotations.ExportAsync(db, locator, cancellationToken),
            FolderFavourites = await FolderFavouritesAsync(cancellationToken),
        };
    }

    public async Task<UserProgressExport?> UserProgressAsync(int userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var locator = await PublicationLocator.LoadAsync(db, cancellationToken);
        var titles = await db.ReadingProgress.AsNoTracking().Where(p => p.UserId == userId)
            .Select(p => new { p.PublicationId, p.Publication!.Title }).ToDictionaryAsync(p => p.PublicationId, p => p.Title, cancellationToken);
        var progress = await ProgressAsync(locator, userId, cancellationToken);
        var entries = progress.Select(p => new UserProgressEntry(
            titles.GetValueOrDefault(locator.Find(p.Library, p.Path) ?? 0) ?? p.Path,
            p.Library,
            p.Path,
            p.Document,
            p.Progression,
            p.Page,
            p.IsFinished,
            p.Modified));
        return new UserProgressExport(user.UserName, time.GetUtcNow(), [.. entries]);
    }

    private async Task<TransferConfiguration> ConfigurationAsync(CancellationToken cancellationToken)
    {
        var stored = definitions.List();
        var libraries = await db.Libraries.AsNoTracking().OrderBy(l => l.Position).ThenBy(l => l.Name).ToListAsync(cancellationToken);
        var settings = await db.Settings.AsNoTracking().Where(s => s.Key.StartsWith(TransferValidator.SettingPrefix))
            .OrderBy(s => s.Key).Select(s => new TransferSetting(s.Key, s.Value)).ToListAsync(cancellationToken);
        var exported = libraries
            .Select(l => new TransferLibrary(
                l.Name,
                l.IsRestricted,
                l.AllowAnonymous,
                stored.FirstOrDefault(s => s.Source == LibrarySource.Managed && string.Equals(s.Definition.Name.Trim(), l.Name, StringComparison.OrdinalIgnoreCase))?.Definition))
            .ToList();
        return new TransferConfiguration(exported, settings);
    }

    private async Task<IReadOnlyList<TransferMetadata>> MetadataAsync(PublicationLocator locator, CancellationToken cancellationToken) =>
        [.. (await metadata.ExportAsync(cancellationToken))
            .Select(r => (Record: r, Key: locator.KeyOf(r.PublicationId)))
            .Where(r => r.Key is not null)
            .Select(r => new TransferMetadata(
                r.Key!.Library,
                r.Key.Path,
                r.Record.Override,
                [.. r.Record.History.Select(e => new TransferMetadataEdit(e.Kind, e.Override, e.EditedBy, e.EditedAt))]))];

    private async Task<IReadOnlyList<TransferFavourite>> FavouritesAsync(PublicationLocator locator, CancellationToken cancellationToken)
    {
        var rows = await db.Favourites.AsNoTracking().OrderBy(f => f.UserId).ThenBy(f => f.PublicationId)
            .Select(f => new { f.PublicationId, f.User!.UserName, f.AddedAt })
            .ToListAsync(cancellationToken);
        return [.. rows
            .Select(f => (Row: f, Key: locator.KeyOf(f.PublicationId)))
            .Where(f => f.Key is not null)
            .Select(f => new TransferFavourite(f.Row.UserName, f.Key!.Library, f.Key.Path, f.Row.AddedAt))];
    }

    private async Task<IReadOnlyList<TransferFolderFavourite>> FolderFavouritesAsync(CancellationToken cancellationToken) =>
        await db.FolderFavourites.AsNoTracking().OrderBy(f => f.UserId).ThenBy(f => f.LibraryId).ThenBy(f => f.Path)
            .Select(f => new TransferFolderFavourite(f.User!.UserName, f.Library!.Name, f.Path, f.AddedAt))
            .ToListAsync(cancellationToken);

    private async Task<IReadOnlyList<TransferProgress>> ProgressAsync(PublicationLocator locator, int? userId, CancellationToken cancellationToken)
    {
        var query = db.ReadingProgress.AsNoTracking();
        if (userId is { } id)
        {
            query = query.Where(p => p.UserId == id);
        }

        var rows = await query.OrderBy(p => p.UserId).ThenBy(p => p.PublicationId)
            .Select(p => new { p.PublicationId, p.User!.UserName, p.Document, p.Progression, p.Page, p.IsFinished, p.Modified })
            .ToListAsync(cancellationToken);
        return [.. rows
            .Select(p => (Row: p, Key: locator.KeyOf(p.PublicationId)))
            .Where(p => p.Key is not null)
            .Select(p => new TransferProgress(p.Row.UserName, p.Key!.Library, p.Key.Path, p.Row.Document, p.Row.Progression, p.Row.Page, p.Row.IsFinished, p.Row.Modified))];
    }
}
