using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Covers;
using Opdsy.Server.Library.Paths;

namespace Opdsy.Server.Library.Scanning;

public sealed class ScanFinaliser(CoverStore covers, AudiobookGrouper audiobooks, IOptions<LibraryOptions> options, TimeProvider timeProvider)
{
    public const int ScanHistoryPerLibrary = 100;

    public async Task FinaliseAsync(OpdsyDbContext db, LibraryRoot root, LibraryScan scan, ScanCounters counters, bool walkComplete, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(counters);

        var now = timeProvider.GetUtcNow();
        var cutoff = now - options.Value.Scanning.MissingGracePeriod;
        var libraryId = scan.LibraryId;
        var orphans = new List<string>();
        var shortened = new List<(bool Parts, string Directory)>();

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            if (walkComplete)
            {
                shortened = await VanishingAudiobooksAsync(db, scan, cancellationToken);
                counters.MarkedMissing += await db.LibraryFiles
                    .Where(f => f.LibraryId == libraryId && !f.IsMissing && f.LastSeenScanId != scan.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(f => f.IsMissing, true).SetProperty(f => f.MissingSince, now), cancellationToken);

                await db.Publications
                    .Where(p => p.UnavailableSince == null && p.Files.Any(f => f.LibraryId == libraryId) && p.Files.All(f => f.IsMissing))
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.UnavailableSince, now), cancellationToken);

                var expired = await db.LibraryFiles
                    .Where(f => f.LibraryId == libraryId && f.IsMissing && f.MissingSince != null)
                    .Select(f => new { f.Id, f.MissingSince })
                    .ToListAsync(cancellationToken);
                var purge = expired.Where(f => f.MissingSince <= cutoff).Select(f => f.Id).ToList();
                counters.Purged += await db.LibraryFiles.Where(f => purge.Contains(f.Id)).ExecuteDeleteAsync(cancellationToken);
            }

            orphans = await db.Publications.Where(p => !p.Files.Any()).Select(p => p.Identifier).ToListAsync(cancellationToken);
            await db.Publications.Where(p => !p.Files.Any()).ExecuteDeleteAsync(cancellationToken);
            await DeleteOrphansAsync(db, cancellationToken);

            scan.CompletedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await PruneHistoryAsync(db, libraryId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        foreach (var identifier in orphans)
        {
            covers.Remove(identifier);
        }

        var context = new AudiobookContext(scan, counters, new HashSet<string>(StringComparer.Ordinal));
        foreach (var (parts, directory) in shortened)
        {
            await (parts
                ? audiobooks.AssemblePartsAsync(db, root, directory, context, cancellationToken)
                : audiobooks.AssembleAsync(db, root, directory, context, cancellationToken));
        }
    }

    private static async Task DeleteOrphansAsync(OpdsyDbContext db, CancellationToken cancellationToken)
    {
        await db.Contributors.Where(c => !c.Publications.Any()).ExecuteDeleteAsync(cancellationToken);
        await db.Series.Where(s => !s.Publications.Any()).ExecuteDeleteAsync(cancellationToken);
        await db.Tags.Where(t => !t.Publications.Any()).ExecuteDeleteAsync(cancellationToken);
    }

    private static async Task PruneHistoryAsync(OpdsyDbContext db, int libraryId, CancellationToken cancellationToken)
    {
        var oldestKept = await db.LibraryScans
            .Where(s => s.LibraryId == libraryId && s.CompletedAt != null)
            .OrderByDescending(s => s.Id)
            .Skip(ScanHistoryPerLibrary - 1)
            .Select(s => (int?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (oldestKept is { } id)
        {
            await db.LibraryScans
                .Where(s => s.LibraryId == libraryId && s.CompletedAt != null && s.Id < id)
                .ExecuteDeleteAsync(cancellationToken);
        }
    }

    private static async Task<List<(bool Parts, string Directory)>> VanishingAudiobooksAsync(OpdsyDbContext db, LibraryScan scan, CancellationToken cancellationToken)
    {
        var paths = await db.LibraryFiles
            .Where(f => f.LibraryId == scan.LibraryId && !f.IsMissing && f.LastSeenScanId != scan.Id && f.PublicationId != null)
            .Select(f => f.RelativePath)
            .ToListAsync(cancellationToken);
        return [.. paths.Where(p => AudiobookGrouper.IsGroupedTrack(p) || AudiobookGrouper.IsPart(p)).Select(p => (AudiobookGrouper.IsPart(p), AudiobookGrouper.DirectoryOf(p))).Distinct().Order()];
    }
}
