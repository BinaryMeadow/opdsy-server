namespace Opdsy.Server.Library.Covers;

public sealed class ImageCache
{
    private static readonly TimeSpan StaleTemporaryAge = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan PersistInterval = TimeSpan.FromHours(1);

    private readonly Lock gate = new();
    private readonly TimeProvider timeProvider;
    private readonly string[] excludedPrefixes;
    private readonly LinkedList<string> lru = new();
    private Dictionary<string, Entry>? index;
    private long totalBytes;

    public ImageCache(string directory, long sizeLimitBytes, TimeProvider timeProvider, IEnumerable<string>? excludedDirectories = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfLessThan(sizeLimitBytes, 1);
        Directory = Path.GetFullPath(directory);
        SizeLimitBytes = sizeLimitBytes;
        this.timeProvider = timeProvider;
        excludedPrefixes = [.. (excludedDirectories ?? []).Select(d => d.Trim('/') + "/")];
    }

    public string Directory { get; }

    public long SizeLimitBytes { get; }

    public long TotalBytes
    {
        get
        {
            lock (gate)
            {
                EnsureIndex();
                return totalBytes;
            }
        }
    }

    public void Warm()
    {
        lock (gate)
        {
            EnsureIndex();
        }
    }

    public async Task WriteAsync(string key, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        var path = PathFor(key);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = TemporaryPath(path);
        await File.WriteAllBytesAsync(temporary, data, cancellationToken);
        Commit(key, path, temporary, data.Length);
    }

    public void Write(string key, ReadOnlySpan<byte> data)
    {
        var path = PathFor(key);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = TemporaryPath(path);
        File.WriteAllBytes(temporary, data);
        Commit(key, path, temporary, data.Length);
    }

    public async Task<byte[]?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        if (!TryGetPath(key, out var path))
        {
            return null;
        }

        try
        {
            return await File.ReadAllBytesAsync(path, cancellationToken);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            Forget(key, null);
            return null;
        }
    }

    public FileStream? Open(string key)
    {
        if (!TryGetPath(key, out var path))
        {
            return null;
        }

        try
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            Forget(key, null);
            return null;
        }
    }

    public bool TryGetPath(string key, out string path)
    {
        path = PathFor(key);
        Entry? entry;
        DateTime? persist = null;
        lock (gate)
        {
            EnsureIndex();
            if (!index!.TryGetValue(key, out entry))
            {
                return false;
            }

            var now = timeProvider.GetUtcNow().UtcDateTime;
            lru.Remove(entry.Node);
            lru.AddFirst(entry.Node);
            if (now - entry.PersistedAccess >= PersistInterval)
            {
                entry.PersistedAccess = now;
                persist = now;
            }
        }

        if (!File.Exists(path))
        {
            Forget(key, entry);
            return false;
        }

        if (persist is { } stamp)
        {
            TrySetLastWrite(path, stamp);
        }

        return true;
    }

    public bool Contains(string key)
    {
        lock (gate)
        {
            EnsureIndex();
            return index!.ContainsKey(key);
        }
    }

    public void RemovePrefix(string prefix)
    {
        List<string> victims;
        lock (gate)
        {
            EnsureIndex();
            victims = [.. index!.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal))];
            foreach (var key in victims)
            {
                Untrack(key);
            }
        }

        DeleteFiles(victims);
    }

    private static string TemporaryPath(string path) => path + "." + Guid.NewGuid().ToString("N") + ".tmp";

    private static void TrySetLastWrite(string path, DateTime stamp)
    {
        try
        {
            File.SetLastWriteTimeUtc(path, stamp);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }
    }

    private void Commit(string key, string path, string temporary, long length)
    {
        File.Move(temporary, path, overwrite: true);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        TrySetLastWrite(path, now);

        List<string> victims;
        lock (gate)
        {
            EnsureIndex();
            Track(key, length, now);
            victims = Evict(key);
        }

        DeleteFiles(victims);
    }

    private List<string> Evict(string keep)
    {
        List<string> victims = [];
        if (totalBytes <= SizeLimitBytes)
        {
            return victims;
        }

        var target = SizeLimitBytes / 10 * 9;
        var node = lru.Last;
        while (totalBytes > target && node is not null)
        {
            var previous = node.Previous;
            if (node.Value != keep)
            {
                victims.Add(node.Value);
                Untrack(node.Value);
            }

            node = previous;
        }

        return victims;
    }

    private void DeleteFiles(List<string> keys)
    {
        foreach (var key in keys)
        {
            try
            {
                File.Delete(PathFor(key));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }
        }
    }

    private void Forget(string key, Entry? expected)
    {
        lock (gate)
        {
            if (index is not null && index.TryGetValue(key, out var current) && (expected is null || ReferenceEquals(current, expected)))
            {
                Untrack(key);
            }
        }
    }

    private void Untrack(string key)
    {
        if (index!.Remove(key, out var entry))
        {
            totalBytes -= entry.Length;
            lru.Remove(entry.Node);
        }
    }

    private void Track(string key, long length, DateTime lastAccess)
    {
        Untrack(key);
        var entry = new Entry(length, lastAccess, lru.AddFirst(key));
        index![key] = entry;
        totalBytes += length;
    }

    private void EnsureIndex()
    {
        if (index is not null)
        {
            return;
        }

        index = new Dictionary<string, Entry>(StringComparer.Ordinal);
        lru.Clear();
        totalBytes = 0;
        if (!System.IO.Directory.Exists(Directory))
        {
            return;
        }

        List<(string Key, long Length, DateTime LastAccess)> found = [];
        foreach (var file in new DirectoryInfo(Directory).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            var key = Path.GetRelativePath(Directory, file.FullName).Replace('\\', '/');
            if (Array.Exists(excludedPrefixes, p => key.StartsWith(p, StringComparison.Ordinal)))
            {
                continue;
            }

            if (file.Extension == ".tmp")
            {
                DeleteStale(file);
                continue;
            }

            found.Add((key, file.Length, file.LastWriteTimeUtc));
        }

        foreach (var (key, length, lastAccess) in found.OrderBy(f => f.LastAccess))
        {
            Track(key, length, lastAccess);
        }
    }

    private void DeleteStale(FileInfo file)
    {
        if (file.LastWriteTimeUtc < timeProvider.GetUtcNow().UtcDateTime - StaleTemporaryAge)
        {
            file.Delete();
        }
    }

    private string PathFor(string key)
    {
        if (string.IsNullOrEmpty(key) || key.Contains("..", StringComparison.Ordinal) || key.Contains('\\', StringComparison.Ordinal) || key[0] == '/' || Path.IsPathRooted(key))
        {
            throw new ArgumentException("Cache keys must be relative paths without traversal.", nameof(key));
        }

        return Path.Combine(Directory, key);
    }

    private sealed class Entry(long length, DateTime lastAccess, LinkedListNode<string> node)
    {
        public long Length { get; } = length;

        public LinkedListNode<string> Node { get; } = node;

        public DateTime PersistedAccess { get; set; } = lastAccess;
    }
}
