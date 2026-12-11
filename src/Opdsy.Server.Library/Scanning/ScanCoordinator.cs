using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Paths;

namespace Opdsy.Server.Library.Scanning;

public interface ILibraryScanScheduler
{
    void RequestScan(int libraryId);

    void RequestScanAll();
}

public sealed partial class ScanCoordinator(
    LibraryCatalogue catalogue,
    LibraryScanner scanner,
    ScanSchedule schedule,
    IOptions<LibraryOptions> options,
    TimeProvider timeProvider,
    ILogger<ScanCoordinator> logger) : BackgroundService, ILibraryScanScheduler
{
    private readonly Channel<int> requests = Channel.CreateUnbounded<int>(new UnboundedChannelOptions { SingleReader = true });
    private readonly ConcurrentDictionary<int, byte> pending = new();
    private readonly ConcurrentDictionary<int, LibraryWatcher> watchers = new();
    private readonly Lock reconciliationGate = new();
    private CancellationTokenSource? reconciliationStop;
    private Task reconciliation = Task.CompletedTask;
    private CancellationToken stopping;
    private bool started;
    private int running;

    public event EventHandler<ScanResult>? ScanCompleted;

    public int? RunningLibraryId => Volatile.Read(ref running) is var id && id > 0 ? id : null;

    public IReadOnlyList<int> QueuedLibraryIds => [.. pending.Keys.Order()];

    public async Task<IReadOnlyList<int>> ApplyLibraryChangesAsync(CancellationToken cancellationToken)
    {
        var ids = await catalogue.SynchroniseAsync(cancellationToken);
        foreach (var (id, watcher) in watchers.ToList())
        {
            if (watchers.TryRemove(id, out _))
            {
                watcher.Dispose();
            }
        }

        RequestScanAll();
        return ids;
    }

    public void RequestScan(int libraryId)
    {
        if (pending.TryAdd(libraryId, 0))
        {
            requests.Writer.TryWrite(libraryId);
        }
    }

    public void RequestScanAll()
    {
        foreach (var id in catalogue.ConfiguredLibraryIds)
        {
            RequestScan(id);
        }
    }

    public override void Dispose()
    {
        schedule.Changed -= OnScheduleChanged;
        lock (reconciliationGate)
        {
            reconciliationStop?.Cancel();
            reconciliationStop?.Dispose();
            reconciliationStop = null;
        }

        foreach (var watcher in watchers.Values)
        {
            watcher.Dispose();
        }

        watchers.Clear();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await catalogue.SynchroniseAsync(stoppingToken);
        await schedule.LoadAsync(stoppingToken);
        lock (reconciliationGate)
        {
            stopping = stoppingToken;
            started = true;
        }

        schedule.Changed += OnScheduleChanged;
        RestartReconciliation(schedule.Current.ReconciliationInterval);
        RequestScanAll();
        try
        {
            await foreach (var libraryId in requests.Reader.ReadAllAsync(stoppingToken))
            {
                pending.TryRemove(libraryId, out _);
                Volatile.Write(ref running, libraryId);
                await RunScanAsync(libraryId, stoppingToken);
                Volatile.Write(ref running, 0);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            LogStopping();
        }

        schedule.Changed -= OnScheduleChanged;
        Task last;
        lock (reconciliationGate)
        {
            last = reconciliation;
        }

        await last.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private void OnScheduleChanged(object? sender, ScanScheduleSnapshot snapshot)
    {
        RestartReconciliation(snapshot.ReconciliationInterval);
        if (snapshot.WatcherEnabled)
        {
            foreach (var id in catalogue.ConfiguredLibraryIds)
            {
                UpdateWatcher(id, ScanOutcome.Completed);
            }

            RequestScanAll();
        }
        else
        {
            foreach (var id in watchers.Keys.ToList())
            {
                if (watchers.TryRemove(id, out var watcher))
                {
                    watcher.Dispose();
                }
            }
        }

        LogScheduleChanged(snapshot.WatcherEnabled, snapshot.ReconciliationInterval);
    }

    private void RestartReconciliation(TimeSpan? interval)
    {
        lock (reconciliationGate)
        {
            if (!started)
            {
                return;
            }

            reconciliationStop?.Cancel();
            reconciliationStop?.Dispose();
            reconciliationStop = null;
            if (interval is not { } period || stopping.IsCancellationRequested)
            {
                return;
            }

            reconciliationStop = CancellationTokenSource.CreateLinkedTokenSource(stopping);
            reconciliation = ReconcileAsync(period, reconciliationStop.Token);
        }
    }

    private async Task RunScanAsync(int libraryId, CancellationToken stoppingToken)
    {
        try
        {
            var result = await scanner.ScanAsync(libraryId, stoppingToken);
            UpdateWatcher(libraryId, result.Outcome);
            ScanCompleted?.Invoke(this, result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogScanFailed(libraryId, ex);
        }
    }

    private async Task ReconcileAsync(TimeSpan interval, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(interval, timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                RequestScanAll();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutdown was requested, so stop quietly.
        }
    }

    private void UpdateWatcher(int libraryId, ScanOutcome outcome)
    {
        var scanning = options.Value.Scanning;
        if (outcome != ScanOutcome.Completed || !schedule.Current.WatcherEnabled)
        {
            if (watchers.TryRemove(libraryId, out var stale))
            {
                stale.Dispose();
            }

            return;
        }

        if (watchers.ContainsKey(libraryId))
        {
            return;
        }

        try
        {
            var path = catalogue.RootPathOf(libraryId);
            if (path is not null)
            {
                var root = new PathGuard(path).Root;
                LibraryWatcher? watcher = new LibraryWatcher(libraryId, root, scanning.WatcherDebounce, timeProvider, RequestScan);
                try
                {
                    if (watchers.TryAdd(libraryId, watcher))
                    {
                        watcher = null;
                        LogWatching(libraryId, root);
                    }
                }
                finally
                {
                    watcher?.Dispose();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or PlatformNotSupportedException)
        {
            LogWatcherFailed(libraryId, ex.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Scan of library {LibraryId} failed")]
    private partial void LogScanFailed(int libraryId, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "File watcher for library {LibraryId} could not start, relying on reconciliation scans: {Reason}")]
    private partial void LogWatcherFailed(int libraryId, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Watching library {LibraryId} at {RootPath} for changes")]
    private partial void LogWatching(int libraryId, string rootPath);

    [LoggerMessage(Level = LogLevel.Information, Message = "Scan schedule changed: watcher {WatcherEnabled}, full rescan {Interval}")]
    private partial void LogScheduleChanged(bool watcherEnabled, TimeSpan? interval);

    [LoggerMessage(Level = LogLevel.Information, Message = "Library scanning stopping")]
    private partial void LogStopping();
}
