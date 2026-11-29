using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Opdsy.Server.Metadata.Online;

public sealed record CachedResponse(string? Body);

public interface IMetadataResponseStore
{
    Task<CachedResponse?> GetAsync(string key, DateTimeOffset now, CancellationToken cancellationToken);

    Task SetAsync(string key, string provider, CachedResponse response, DateTimeOffset expiresAt, CancellationToken cancellationToken);
}

public sealed class MetadataResponseCache(IMetadataResponseStore? store, TimeProvider time, int maxMemoryEntries = 2000)
{
    private readonly ConcurrentDictionary<string, (CachedResponse Response, DateTimeOffset ExpiresAt)> memory = new(StringComparer.Ordinal);

    public int MemoryCount => memory.Count;

    public static string Key(string provider, string requestKey) =>
        provider + ":" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(requestKey)));

    public async Task<CachedResponse?> GetAsync(string key, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (memory.TryGetValue(key, out var entry))
        {
            if (entry.ExpiresAt > now)
            {
                return entry.Response;
            }

            memory.TryRemove(key, out _);
        }

        if (store is null)
        {
            return null;
        }

        var stored = await store.GetAsync(key, now, cancellationToken);
        if (stored is not null)
        {
            Remember(key, stored, now.AddMinutes(30));
        }

        return stored;
    }

    public async Task SetAsync(string key, string provider, CachedResponse response, TimeSpan duration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (duration <= TimeSpan.Zero)
        {
            return;
        }

        var expires = time.GetUtcNow().Add(duration);
        Remember(key, response, expires);
        if (store is not null)
        {
            await store.SetAsync(key, provider, response, expires, cancellationToken);
        }
    }

    public void Clear() => memory.Clear();

    private void Remember(string key, CachedResponse response, DateTimeOffset expires)
    {
        if (memory.Count >= maxMemoryEntries)
        {
            var now = time.GetUtcNow();
            foreach (var stale in memory.Where(e => e.Value.ExpiresAt <= now).Select(e => e.Key).ToList())
            {
                memory.TryRemove(stale, out _);
            }

            if (memory.Count >= maxMemoryEntries)
            {
                memory.Clear();
            }
        }

        memory[key] = (response, expires);
    }
}

public sealed class ProviderThrottle(TimeProvider time)
{
    private readonly ConcurrentDictionary<string, Gate> gates = new(StringComparer.Ordinal);

    public async Task<IDisposable> AcquireAsync(string provider, TimeSpan interval, CancellationToken cancellationToken)
    {
        var gate = gates.GetOrAdd(provider, _ => new Gate());
        await gate.Lock.WaitAsync(cancellationToken);
        try
        {
            if (gate.Last is { } last && interval > TimeSpan.Zero)
            {
                var wait = last + interval - time.GetUtcNow();
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, time, cancellationToken);
                }
            }
        }
        catch
        {
            gate.Lock.Release();
            throw;
        }

        return new Lease(gate, time);
    }

    public IDisposable? TryAcquire(string provider, TimeSpan interval)
    {
        var gate = gates.GetOrAdd(provider, _ => new Gate());
        if (!gate.Lock.Wait(0))
        {
            return null;
        }

        if (gate.Last is { } last && interval > TimeSpan.Zero && last + interval > time.GetUtcNow())
        {
            gate.Lock.Release();
            return null;
        }

        return new Lease(gate, time);
    }

    private sealed class Gate
    {
        public SemaphoreSlim Lock { get; } = new(1, 1);

        public DateTimeOffset? Last { get; set; }
    }

    private sealed class Lease(Gate gate, TimeProvider time) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
            {
                gate.Last = time.GetUtcNow();
                gate.Lock.Release();
            }
        }
    }
}
