namespace Opdsy.Server.Library.Covers;

public sealed class ImageCache
{
    private static readonly TimeSpan StaleTemporaryAge = TimeSpan.FromMinutes(10);

    private readonly Lock gate = new();
    private readonly TimeProvider timeProvider;
    private readonly string[] excludedPrefixes;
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
            lock (gate)
            {
                Forget(key);
            }

            return null;
        }
    }

    public bool TryGetPath(string key, out string path)
    {
        path = PathFor(key);
        lock (gate)
        {
            EnsureIndex();
            if (!index!.TryGetValue(key, out var entry) || !File.Exists(path))
            {
                Forget(key);
                return false;
            }

            var now = timeProvider.GetUtcNow().UtcDateTime;
            index[key] = entry with { LastAccess = now };
            File.SetLastWriteTimeUtc(path, now);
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
        lock (gate)
        {
            EnsureIndex();
            foreach (var key in index!.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
            {
                Delete(key);
            }
        }
    }

    private static string TemporaryPath(string path) => path + "." + Guid.NewGuid().ToString("N") + ".tmp";

    private void Commit(string key, string path, string temporary, long length)
    {
        File.Move(temporary, path, overwrite: true);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        File.SetLastWriteTimeUtc(path, now);

        lock (gate)
        {
            EnsureIndex();
            Track(key, length, now);
            Evict(key);
        }
    }

    private void Evict(string keep)
    {
        if (totalBytes <= SizeLimitBytes)
        {
            return;
        }

        foreach (var key in index!.OrderBy(e => e.Value.LastAccess).Select(e => e.Key).ToList())
        {
            if (totalBytes <= SizeLimitBytes)
            {
                return;
            }

            if (key != keep)
            {
                Delete(key);
            }
        }
    }

    private void Delete(string key)
    {
        try
        {
            File.Delete(PathFor(key));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        Forget(key);
    }

    private void Forget(string key)
    {
        if (index!.Remove(key, out var entry))
        {
            totalBytes -= entry.Length;
        }
    }

    private void Track(string key, long length, DateTime lastAccess)
    {
        Forget(key);
        index![key] = new Entry(length, lastAccess);
        totalBytes += length;
    }

    private void EnsureIndex()
    {
        if (index is not null)
        {
            return;
        }

        index = new Dictionary<string, Entry>(StringComparer.Ordinal);
        totalBytes = 0;
        if (!System.IO.Directory.Exists(Directory))
        {
            return;
        }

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

            Track(key, file.Length, file.LastWriteTimeUtc);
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

    private readonly record struct Entry(long Length, DateTime LastAccess);
}
