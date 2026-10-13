namespace Opdsy.Server.Library.Scanning;

public sealed class LibraryWatcher : IDisposable
{
    private readonly FileSystemWatcher watcher;
    private readonly ITimer timer;
    private readonly TimeSpan debounce;

    public LibraryWatcher(int libraryId, string root, TimeSpan debounce, TimeProvider timeProvider, Action<int> onChange)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(onChange);
        LibraryId = libraryId;
        this.debounce = debounce;
        timer = timeProvider.CreateTimer(_ => onChange(libraryId), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        watcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            InternalBufferSize = 64 * 1024,
        };
        watcher.Created += (_, _) => Touch();
        watcher.Changed += (_, _) => Touch();
        watcher.Deleted += (_, _) => Touch();
        watcher.Renamed += (_, _) => Touch();
        watcher.Error += (_, _) => timer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        watcher.EnableRaisingEvents = true;
    }

    public int LibraryId { get; }

    public void Touch() => timer.Change(debounce, Timeout.InfiniteTimeSpan);

    public void Dispose()
    {
        watcher.Dispose();
        timer.Dispose();
    }
}
