using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Organisation.Import;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Admin.Publications;

public sealed partial class PublicationDeletionService(
    OpdsyDbContext db,
    LibraryCatalogue catalogue,
    ILibraryScanScheduler scheduler,
    IAuditLog audit,
    PublicationAdminService publications,
    ILogger<PublicationDeletionService> logger)
{
    public const string NotFound = "The publication was not found.";
    public const string ReadOnlyLibrary = "Only publications whose files are all in managed libraries can be deleted. The server never writes to filesystem or hybrid libraries.";

    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static readonly EnumerationOptions EveryEntry = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false,
    };

    public async Task<AdminResult<bool>> DeleteAsync(int publicationId, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var title = await db.Publications.AsNoTracking().Where(p => p.Id == publicationId).Select(p => p.Title).FirstOrDefaultAsync(cancellationToken);
            if (title is null)
            {
                return AdminResult.Fail<bool>(StatusCodes.Status404NotFound, NotFound);
            }

            var files = await db.LibraryFiles.AsNoTracking().Where(f => f.PublicationId == publicationId).ToListAsync(cancellationToken);
            var present = new List<(int LibraryId, string Root, string FullPath)>();
            foreach (var file in files)
            {
                var root = Root(file.LibraryId);
                if (root is null || !root.Guard.TryResolve(file.RelativePath, out var fullPath) || !File.Exists(fullPath))
                {
                    continue;
                }

                if (!publications.IsManaged(file.LibraryId))
                {
                    return AdminResult.Fail<bool>(StatusCodes.Status409Conflict, ReadOnlyLibrary);
                }

                present.Add((file.LibraryId, root.Guard.Root, fullPath));
            }

            foreach (var (_, _, fullPath) in present)
            {
                File.Delete(fullPath);
            }

            foreach (var (_, root, fullPath) in present)
            {
                RemoveEmptyFolders(root, Path.GetDirectoryName(fullPath));
            }

            await publications.RemoveFileRecordsAsync([.. files.Select(f => f.Id)], cancellationToken, keepPublicationsWithUserState: false);
            await db.Publications.Where(p => p.Id == publicationId).ExecuteDeleteAsync(cancellationToken);
            LogDeleted(publicationId, present.Count);
            var paths = string.Join(", ", files.Select(f => $"'{f.RelativePath}'"));
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.PublicationDeleted, actor, $"Deleted publication {publicationId} '{title}' and {present.Count} file(s): {paths}."), cancellationToken);
            foreach (var libraryId in present.Select(p => p.LibraryId).Distinct())
            {
                scheduler.RequestScan(libraryId);
            }

            return AdminResult.Ok(true);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static void RemoveEmptyFolders(string root, string? directory)
    {
        var top = Path.TrimEndingDirectorySeparator(root);
        while (directory is not null
            && !string.Equals(Path.TrimEndingDirectorySeparator(directory), top, StringComparison.Ordinal)
            && directory.StartsWith(top, StringComparison.Ordinal)
            && Directory.Exists(directory)
            && Directory.EnumerateFileSystemEntries(directory, "*", EveryEntry).All(e => IncomingClutter.IsClutter(Path.GetFileName(e))))
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                return;
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }

            directory = Path.GetDirectoryName(directory);
        }
    }

    private LibraryRoot? Root(int libraryId) =>
        catalogue.DefinitionOf(libraryId) is { } definition ? new LibraryRoot(libraryId, definition.RootPath, definition.Include, definition.Exclude) : null;

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted publication {PublicationId} and {Files} file(s)")]
    private partial void LogDeleted(int publicationId, int files);
}
