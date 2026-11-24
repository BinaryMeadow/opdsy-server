using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Auth.Transfer;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Admin.Transfer;

public sealed partial class TransferImporter(
    OpdsyDbContext db,
    UserTransfer users,
    LibraryDefinitionStore definitions,
    ScanCoordinator coordinator,
    TransferApplier applier,
    PendingTransferStore pending,
    ILogger<TransferImporter> logger)
{
    public async Task<ImportSummary> ImportAsync(TransferContents contents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contents);
        var errors = TransferValidator.Validate(contents);
        if (errors.Count > 0)
        {
            throw new TransferValidationException(errors);
        }

        var warnings = new List<string>();
        var libraries = await ImportLibrariesAsync(contents.Configuration.Libraries, warnings, cancellationToken);
        var settings = await ImportSettingsAsync(contents.Configuration.Settings, cancellationToken);
        var userResult = await users.ImportAsync(contents.Users, cancellationToken);
        await ApplyAccessFlagsAsync(contents.Configuration.Libraries, cancellationToken);
        var outcome = await applier.ApplyAsync(new PendingTransfer(contents.Metadata, contents.Progress) { Favourites = contents.Favourites, Annotations = contents.Annotations }, cancellationToken);
        var folders = await ImportFolderFavouritesAsync(contents.FolderFavourites, cancellationToken);
        await pending.MergeAsync(outcome.Remaining, cancellationToken);
        var waiting = await pending.CountAsync(cancellationToken);
        var favourites = outcome.Favourites + folders;
        LogImported(userResult.Imported, libraries, settings, outcome.Metadata, outcome.Progress, favourites, outcome.Annotations, waiting);
        return new ImportSummary(userResult.Imported, userResult.Skipped, libraries, settings, outcome.Metadata, outcome.Progress, favourites, outcome.Annotations, waiting, warnings);
    }

    private async Task<int> ImportLibrariesAsync(IReadOnlyList<TransferLibrary> libraries, List<string> warnings, CancellationToken cancellationToken)
    {
        var existing = definitions.List().Select(l => l.Definition.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = 0;
        foreach (var library in libraries.Where(l => l.Definition is not null && !existing.Contains(l.Name.Trim())))
        {
            var result = await definitions.AddAsync(library.Definition!, cancellationToken);
            if (result.Succeeded)
            {
                added++;
            }
            else
            {
                warnings.Add($"Library '{library.Name}' was not added: {string.Join(" ", result.Errors)}");
            }
        }

        if (added > 0)
        {
            await coordinator.ApplyLibraryChangesAsync(cancellationToken);
        }

        return added;
    }

    private async Task<int> ImportFolderFavouritesAsync(IReadOnlyList<TransferFolderFavourite> items, CancellationToken cancellationToken)
    {
        if (items.Count == 0)
        {
            return 0;
        }

        var userIds = await db.Users.AsNoTracking().Select(u => new { u.Id, u.UserName }).ToListAsync(cancellationToken);
        var libraryIds = await db.Libraries.AsNoTracking().Select(l => new { l.Id, l.Name }).ToListAsync(cancellationToken);
        var existing = (await db.FolderFavourites.AsNoTracking().Select(f => new { f.UserId, f.LibraryId, f.Path }).ToListAsync(cancellationToken))
            .Select(f => (f.UserId, f.LibraryId, f.Path)).ToHashSet();
        var added = 0;
        foreach (var item in items)
        {
            var user = userIds.FirstOrDefault(u => string.Equals(u.UserName, item.UserName, StringComparison.OrdinalIgnoreCase));
            var library = libraryIds.FirstOrDefault(l => string.Equals(l.Name, item.Library.Trim(), StringComparison.OrdinalIgnoreCase));
            if (user is null || library is null || !existing.Add((user.Id, library.Id, item.Path)))
            {
                continue;
            }

            db.FolderFavourites.Add(new FolderFavourite { UserId = user.Id, LibraryId = library.Id, Path = item.Path, AddedAt = item.AddedAt });
            added++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return added;
    }

    private async Task<int> ImportSettingsAsync(IReadOnlyList<TransferSetting> settings, CancellationToken cancellationToken)
    {
        var existing = await db.Settings.AsNoTracking().Select(s => s.Key).ToListAsync(cancellationToken);
        var added = 0;
        foreach (var setting in settings.Where(s => !existing.Contains(s.Key, StringComparer.Ordinal)).DistinctBy(s => s.Key, StringComparer.Ordinal))
        {
            db.Settings.Add(new Setting { Key = setting.Key, Value = setting.Value });
            added++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return added;
    }

    private async Task ApplyAccessFlagsAsync(IReadOnlyList<TransferLibrary> libraries, CancellationToken cancellationToken)
    {
        var flagged = libraries.Where(l => l.Restricted || l.AllowAnonymous).ToList();
        if (flagged.Count == 0)
        {
            return;
        }

        var targets = await db.Libraries.Where(l => !l.IsRestricted && !l.AllowAnonymous).ToListAsync(cancellationToken);
        foreach (var target in targets)
        {
            if (flagged.FirstOrDefault(l => string.Equals(l.Name.Trim(), target.Name, StringComparison.OrdinalIgnoreCase)) is { } source)
            {
                target.IsRestricted = source.Restricted;
                target.AllowAnonymous = source.AllowAnonymous;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Imported {Users} users, {Libraries} libraries, {Settings} settings, {Metadata} metadata edits, {Progress} reading positions, {Favourites} favourites and {Annotations} annotations; {Pending} items wait for their books")]
    private partial void LogImported(int users, int libraries, int settings, int metadata, int progress, int favourites, int annotations, int pending);
}

public sealed class TransferValidationException : Exception
{
    public TransferValidationException()
        : this([])
    {
    }

    public TransferValidationException(string message)
        : base(message)
    {
        Errors = [message];
    }

    public TransferValidationException(string message, Exception innerException)
        : base(message, innerException)
    {
        Errors = [message];
    }

    public TransferValidationException(IReadOnlyList<string> errors)
        : base("The archive failed validation.")
    {
        Errors = errors;
    }

    public IReadOnlyList<string> Errors { get; }
}
