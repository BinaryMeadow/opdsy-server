using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Admin.Libraries;

public sealed record ScanHistoryItem(int Id, int LibraryId, string LibraryName, DateTimeOffset StartedAt, DateTimeOffset? CompletedAt, int FilesProcessed, int FilesFailed);

public sealed record ScanStatus(int? Running, IReadOnlyList<int> Queued, IReadOnlyList<ScanHistoryItem> History);

public sealed class ScanAdminService(OpdsyDbContext db, LibraryCatalogue catalogue, ScanCoordinator coordinator)
{
    public const int HistoryLimit = 100;

    public async Task<ScanStatus> StatusAsync(int? libraryId, CancellationToken cancellationToken)
    {
        var scans = db.LibraryScans.AsNoTracking();
        if (libraryId is { } library)
        {
            scans = scans.Where(s => s.LibraryId == library);
        }

        var history = await scans.OrderByDescending(s => s.Id).Take(HistoryLimit)
            .Select(s => new ScanHistoryItem(s.Id, s.LibraryId, s.Library!.Name, s.StartedAt, s.CompletedAt, s.FilesProcessed, s.FilesFailed))
            .ToListAsync(cancellationToken);
        return new ScanStatus(coordinator.RunningLibraryId, coordinator.QueuedLibraryIds, history);
    }

    public async Task<string?> RunningLibraryNameAsync(CancellationToken cancellationToken) =>
        coordinator.RunningLibraryId is { } id
            ? await db.Libraries.AsNoTracking().Where(l => l.Id == id).Select(l => l.Name).FirstOrDefaultAsync(cancellationToken) ?? $"library {id}"
            : null;

    public bool Request(int libraryId)
    {
        if (catalogue.RootPathOf(libraryId) is null)
        {
            return false;
        }

        coordinator.RequestScan(libraryId);
        return true;
    }

    public void RequestAll() => coordinator.RequestScanAll();
}
