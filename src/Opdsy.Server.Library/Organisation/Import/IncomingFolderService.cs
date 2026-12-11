using System.Collections.Concurrent;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Library.Organisation.Import;

public sealed record IncomingWaitingFile(string Path, string Reason);

public sealed record IncomingFolderStatus(
    string Path,
    bool Exists,
    DateTimeOffset? CheckedAt,
    DateTimeOffset? FiledAt,
    int Filed,
    int Settling,
    IReadOnlyList<IncomingWaitingFile> Waiting);

public sealed partial class IncomingFolderService(
    LibraryCatalogue catalogue,
    ImportService imports,
    ScanSchedule schedule,
    TimeProvider timeProvider,
    ILogger<IncomingFolderService> logger) : BackgroundService
{
    public const string ActorName = "incoming-folder";
    public const int MaxWaitingListed = 200;

    private static readonly EnumerationOptions WalkOptions = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false,
    };

    private static readonly EnumerationOptions EveryEntry = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false,
    };

    private readonly ConcurrentDictionary<int, FolderState> states = new();
    private readonly SemaphoreSlim gate = new(1, 1);

    public IncomingFolderStatus? StatusOf(int libraryId)
    {
        if (catalogue.DefinitionOf(libraryId)?.IncomingPath is not { } path)
        {
            return null;
        }

        var state = states.GetValueOrDefault(libraryId);
        return state is null || state.Path != path
            ? new IncomingFolderStatus(path, Directory.Exists(path), null, null, 0, 0, [])
            : state.ToStatus();
    }

    public async Task<IncomingFolderStatus?> CheckNowAsync(int libraryId, CancellationToken cancellationToken)
    {
        if (catalogue.DefinitionOf(libraryId)?.IncomingPath is not { } path)
        {
            return null;
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            await CheckAsync(libraryId, path, force: true, cancellationToken);
        }
        finally
        {
            gate.Release();
        }

        return StatusOf(libraryId);
    }

    public async Task CheckAllAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var incoming = catalogue.ConfiguredLibraryIds
                .Select(libraryId => (LibraryId: libraryId, Path: catalogue.DefinitionOf(libraryId)?.IncomingPath))
                .Where(l => l.Path is not null);
            foreach (var (libraryId, path) in incoming)
            {
                await CheckAsync(libraryId, path!, force: false, cancellationToken);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = (await schedule.LoadAsync(stoppingToken)).IncomingInterval;
        using var timer = new PeriodicTimer(interval, timeProvider);
        void OnIncomingChanged(object? sender, TimeSpan period) => timer.Period = period;
        schedule.IncomingChanged += OnIncomingChanged;
        try
        {
            do
            {
                try
                {
                    await CheckAllAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    LogCheckFailed(ex.Message);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown was requested, so stop quietly.
        }
        finally
        {
            schedule.IncomingChanged -= OnIncomingChanged;
        }
    }

    private async Task CheckAsync(int libraryId, string path, bool force, CancellationToken cancellationToken)
    {
        var state = states.AddOrUpdate(libraryId, _ => new FolderState(path), (_, existing) => existing.Path == path ? existing : new FolderState(path));
        state.CheckedAt = timeProvider.GetUtcNow();
        if (!EnsureExists(path))
        {
            state.Exists = false;
            return;
        }

        state.Exists = true;
        var snapshot = Snapshot(path);
        var settled = force || snapshot == state.LastSeen;
        state.LastSeen = snapshot;
        if (snapshot.Length == 0 || (!force && snapshot == state.LastProcessed))
        {
            state.Settling = 0;
            if (snapshot.Length == 0)
            {
                state.Waiting = [];
                RemoveEmptyFolders(path);
            }

            return;
        }

        if (!settled)
        {
            state.Settling = CountUnprocessed(snapshot, state.LastProcessed);
            return;
        }

        var result = await imports.ImportFolderAsync(libraryId, path, new OrganisationActor(ActorName, null), cancellationToken);
        RemoveEmptyFolders(path);
        state.Settling = 0;
        state.LastProcessed = snapshot;
        state.LastSeen = Snapshot(path);
        if (result.Value is not { } view)
        {
            state.Waiting = [new IncomingWaitingFile("", result.Error?.Message ?? "The incoming folder could not be filed.")];
            return;
        }

        var moved = view.Items.Count(i => i.State == ImportItemState.Moved);
        if (moved > 0)
        {
            state.Filed = moved;
            state.FiledAt = timeProvider.GetUtcNow();
            LogFiled(libraryId, moved);
        }

        state.Waiting = [.. view.Items
            .Where(i => i.State != ImportItemState.Moved)
            .Take(MaxWaitingListed)
            .Select(i => new IncomingWaitingFile(i.Source, i.Detail ?? "The file was not filed."))];
    }

    private bool EnsureExists(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogMissing(path, ex.Message);
            return false;
        }
    }

    private static string Snapshot(string root)
    {
        var lines = Directory.EnumerateFiles(root, "*", WalkOptions)
            .Where(f => !IncomingClutter.IsInClutter(root, f))
            .Select(f => (File: f, Relative: Path.GetRelativePath(root, f)))
            .Select(f =>
            {
                var info = new FileInfo(f.File);
                return $"{f.Relative}\t{info.Length}\t{info.LastWriteTimeUtc.Ticks}";
            })
            .Order(StringComparer.Ordinal);
        return string.Join('\n', lines);
    }

    private static int CountUnprocessed(string snapshot, string? processed)
    {
        var known = string.IsNullOrEmpty(processed) ? new HashSet<string>(StringComparer.Ordinal) : processed.Split('\n').ToHashSet(StringComparer.Ordinal);
        return snapshot.Split('\n').Count(line => !known.Contains(line));
    }

    private static void RemoveEmptyFolders(string root)
    {
        var directories = Directory.EnumerateDirectories(root, "*", WalkOptions)
            .Where(d => !IncomingClutter.IsInClutter(root, d))
            .OrderByDescending(d => d.Length)
            .ToList();
        foreach (var directory in directories)
        {
            try
            {
                if (Directory.EnumerateFileSystemEntries(directory, "*", EveryEntry).All(e => IncomingClutter.IsClutter(Path.GetFileName(e))))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Tidying leftover folders is best effort; the next check tries again.
            }
        }
    }

    public override void Dispose()
    {
        gate.Dispose();
        base.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Incoming folder of library {LibraryId}: {Count} filed")]
    private partial void LogFiled(int libraryId, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The incoming folder {Path} is not available: {Reason}")]
    private partial void LogMissing(string path, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Checking the incoming folders failed: {Reason}")]
    private partial void LogCheckFailed(string reason);

    private sealed class FolderState(string path)
    {
        public string Path { get; } = path;
        public bool Exists { get; set; }
        public DateTimeOffset? CheckedAt { get; set; }
        public DateTimeOffset? FiledAt { get; set; }
        public int Filed { get; set; }
        public int Settling { get; set; }
        public string? LastSeen { get; set; }
        public string? LastProcessed { get; set; }
        public IReadOnlyList<IncomingWaitingFile> Waiting { get; set; } = [];

        public IncomingFolderStatus ToStatus() => new(Path, Exists, CheckedAt, FiledAt, Filed, Settling, Waiting);
    }
}
