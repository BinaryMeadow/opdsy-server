using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Organisation;
using Opdsy.Server.Library.Paths;

namespace Opdsy.Server.Library.Scanning;

public sealed partial class LibraryScanner(
    IServiceScopeFactory scopes,
    LibraryCatalogue catalogue,
    BookExtractor extractor,
    ScanBatchProcessor processor,
    ScanFinaliser finaliser,
    FolderIndexer folders,
    ScanProgressTracker progress,
    IOptions<LibraryOptions> options,
    TimeProvider timeProvider,
    ILogger<LibraryScanner> logger)
{
    public async Task<ScanResult> ScanAsync(int libraryId, CancellationToken cancellationToken)
    {
        var counters = new ScanCounters();
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var library = await db.Libraries.FirstOrDefaultAsync(l => l.Id == libraryId, cancellationToken);
        if (library is null || !catalogue.ConfiguredLibraryIds.Contains(libraryId))
        {
            return new ScanResult(libraryId, null, ScanOutcome.NotConfigured, false, counters);
        }

        var root = new LibraryRoot(library.Id, library.RootPath, library.IncludePatterns, library.ExcludePatterns);
        if (!await IsReachableAsync(db, root, cancellationToken))
        {
            return await MarkOfflineAsync(db, library, null, counters, cancellationToken);
        }

        library.IsOffline = false;
        var scan = await db.LibraryScans.Where(s => s.LibraryId == libraryId && s.CompletedAt == null)
            .OrderByDescending(s => s.Id).FirstOrDefaultAsync(cancellationToken);
        var resumed = scan is not null;
        if (scan is null)
        {
            scan = new LibraryScan { LibraryId = libraryId, StartedAt = timeProvider.GetUtcNow() };
            db.LibraryScans.Add(scan);
        }

        await db.SaveChangesAsync(cancellationToken);
        LogScanStarted(library.Name, scan.Id, resumed);
        var expected = await db.LibraryFiles.CountAsync(f => f.LibraryId == libraryId && !f.IsMissing, cancellationToken);
        var run = progress.Start(libraryId, expected, counters);
        try
        {
            var walked = true;
            try
            {
                await WalkAsync(db, root, scan, counters, run, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                walked = false;
                LogWalkFailed(library.Name, ex.Message);
            }

            if (!await IsReachableAsync(db, root, cancellationToken))
            {
                return await MarkOfflineAsync(db, library, scan.Id, counters, cancellationToken);
            }

            run.Finishing();
            await finaliser.FinaliseAsync(db, root, scan, counters, walked, cancellationToken);
            await folders.RefreshAsync(db, libraryId, onlyUnindexed: false, null, cancellationToken);
        }
        finally
        {
            progress.Finish(run);
        }

        LogScanCompleted(library.Name, scan.Id, counters.Processed, counters.Added, counters.Updated, counters.Moved, counters.Replaced, counters.MarkedMissing, counters.Purged, counters.Failed);
        return new ScanResult(libraryId, scan.Id, ScanOutcome.Completed, resumed, counters);
    }

    private async Task WalkAsync(OpdsyDbContext db, LibraryRoot root, LibraryScan scan, ScanCounters counters, ScanRun run, CancellationToken cancellationToken)
    {
        var batchSize = options.Value.Scanning.BatchSize;
        var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(batchSize * 2) { SingleReader = true, SingleWriter = true });
        using var walkCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var producer = Task.Run(() => ProduceAsync(root, channel.Writer, run, walkCancellation.Token), walkCancellation.Token);
        try
        {
            var batch = new List<string>(batchSize);
            await foreach (var path in channel.Reader.ReadAllAsync(cancellationToken))
            {
                batch.Add(path);
                if (batch.Count >= batchSize)
                {
                    await CommitAsync(db, root, scan, batch, counters, cancellationToken);
                }
            }

            if (batch.Count > 0)
            {
                await CommitAsync(db, root, scan, batch, counters, cancellationToken);
            }
        }
        finally
        {
            await walkCancellation.CancelAsync();
            await producer.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task CommitAsync(OpdsyDbContext db, LibraryRoot root, LibraryScan scan, List<string> batch, ScanCounters counters, CancellationToken cancellationToken)
    {
        await processor.ProcessAsync(db, root, scan, batch, counters, cancellationToken);
        await folders.RefreshAsync(db, root.Id, onlyUnindexed: true, null, cancellationToken);
        batch.Clear();
        db.ChangeTracker.Clear();
        scan.Library = null;
        db.Attach(scan);
        var delay = options.Value.Scanning.ThrottleDelay;
        if (delay > TimeSpan.Zero)
        {
            await Task.Delay(delay, timeProvider, cancellationToken);
        }
    }

    private async Task ProduceAsync(LibraryRoot root, ChannelWriter<string> writer, ScanRun run, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var path in root.EnumerateFiles(extractor.IsSupported))
            {
                run.FileFound();
                await writer.WriteAsync(path, cancellationToken);
            }

            run.DiscoveryFinished();
            writer.TryComplete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            writer.TryComplete(ex);
        }
    }

    private static async Task<bool> IsReachableAsync(OpdsyDbContext db, LibraryRoot root, CancellationToken cancellationToken) =>
        root.Probe() switch
        {
            RootState.Populated => true,
            RootState.Empty => !await db.LibraryFiles.AnyAsync(f => f.LibraryId == root.Id && !f.IsMissing, cancellationToken),
            _ => false,
        };

    private async Task<ScanResult> MarkOfflineAsync(OpdsyDbContext db, Data.Entities.Library library, int? scanId, ScanCounters counters, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await db.Libraries.Where(l => l.Id == library.Id).ExecuteUpdateAsync(s => s.SetProperty(l => l.IsOffline, true), cancellationToken);
        LogLibraryOffline(library.Name, library.RootPath, new LibraryRoot(library.Id, library.RootPath, [], []).Probe() switch
        {
            RootState.Unreadable => "the server's user cannot read the folder (check its permissions or the container's user)",
            RootState.Missing => "the folder does not exist inside the server (check the path and the volume mapping; paths are case-sensitive)",
            _ => "the folder is empty but the library still lists books",
        });
        return new ScanResult(library.Id, scanId, ScanOutcome.Offline, false, counters);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Scan {ScanId} of library {Library} started (resumed: {Resumed})")]
    private partial void LogScanStarted(string library, int scanId, bool resumed);

    [LoggerMessage(Level = LogLevel.Information, Message = "Scan {ScanId} of library {Library} completed: {Processed} files processed, {Added} added, {Updated} updated, {Moved} moved, {Replaced} replaced, {Missing} marked missing, {Purged} purged, {Failed} failed")]
    private partial void LogScanCompleted(string library, int scanId, int processed, int added, int updated, int moved, int replaced, int missing, int purged, int failed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Library {Library} root {RootPath} is unreachable because {Reason}; marked offline and nothing was purged")]
    private partial void LogLibraryOffline(string library, string rootPath, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Walking library {Library} failed: {Reason}; files the scan did not reach are not marked missing")]
    private partial void LogWalkFailed(string library, string reason);
}
