using Opdsy.Server.Library.Covers;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class ImageCacheTests : IDisposable
{
    private readonly TestDirectory directory = new("opdsy-cache-");
    private readonly ManualTimeProvider clock = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Least_recently_used_entries_are_evicted_over_the_limit()
    {
        var cache = new ImageCache(directory.Path, 250, clock);
        await cache.WriteAsync("a/1.jpg", new byte[100], Ct);
        clock.Advance(TimeSpan.FromSeconds(1));
        await cache.WriteAsync("b/1.jpg", new byte[100], Ct);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(cache.TryGetPath("a/1.jpg", out _));
        clock.Advance(TimeSpan.FromSeconds(1));

        await cache.WriteAsync("c/1.jpg", new byte[100], Ct);

        Assert.True(cache.Contains("a/1.jpg"));
        Assert.False(cache.Contains("b/1.jpg"));
        Assert.True(cache.Contains("c/1.jpg"));
        Assert.False(File.Exists(Path.Combine(directory.Path, "b", "1.jpg")));
        Assert.Equal(200, cache.TotalBytes);
    }

    [Fact]
    public async Task Eviction_frees_space_down_to_ninety_percent_of_the_limit_in_one_pass()
    {
        var cache = new ImageCache(directory.Path, 1000, clock);
        for (var i = 0; i < 10; i++)
        {
            await cache.WriteAsync($"{i}.jpg", new byte[100], Ct);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        await cache.WriteAsync("new.jpg", new byte[50], Ct);

        Assert.Equal(850, cache.TotalBytes);
        Assert.False(cache.Contains("0.jpg"));
        Assert.False(cache.Contains("1.jpg"));
        Assert.True(cache.Contains("2.jpg"));
        Assert.True(cache.Contains("new.jpg"));
        Assert.False(File.Exists(Path.Combine(directory.Path, "1.jpg")));
    }

    [Fact]
    public async Task Hits_only_refresh_the_disk_timestamp_after_an_hour()
    {
        var cache = new ImageCache(directory.Path, 1000, clock);
        await cache.WriteAsync("a.jpg", new byte[10], Ct);
        var path = Path.Combine(directory.Path, "a.jpg");
        var written = File.GetLastWriteTimeUtc(path);

        clock.Advance(TimeSpan.FromMinutes(30));
        Assert.True(cache.TryGetPath("a.jpg", out _));
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));

        clock.Advance(TimeSpan.FromMinutes(31));
        Assert.True(cache.TryGetPath("a.jpg", out _));
        Assert.Equal(clock.GetUtcNow().UtcDateTime, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public async Task Index_is_rebuilt_from_disk_keeping_access_order()
    {
        var first = new ImageCache(directory.Path, 1000, clock);
        await first.WriteAsync("old.jpg", new byte[100], Ct);
        clock.Advance(TimeSpan.FromHours(1));
        await first.WriteAsync("new.jpg", new byte[100], Ct);
        await File.WriteAllBytesAsync(Path.Combine(directory.Path, "stale.jpg.tmp"), new byte[10], Ct);
        File.SetLastWriteTimeUtc(Path.Combine(directory.Path, "stale.jpg.tmp"), clock.GetUtcNow().UtcDateTime.AddHours(-1));
        await File.WriteAllBytesAsync(Path.Combine(directory.Path, "fresh.jpg.tmp"), new byte[10], Ct);
        File.SetLastWriteTimeUtc(Path.Combine(directory.Path, "fresh.jpg.tmp"), clock.GetUtcNow().UtcDateTime.AddHours(1));

        var second = new ImageCache(directory.Path, 170, clock);
        clock.Advance(TimeSpan.FromHours(1));
        await second.WriteAsync("newest.jpg", new byte[50], Ct);

        Assert.False(second.Contains("old.jpg"));
        Assert.True(second.Contains("new.jpg"));
        Assert.True(second.Contains("newest.jpg"));
        Assert.False(File.Exists(Path.Combine(directory.Path, "stale.jpg.tmp")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "fresh.jpg.tmp")));
    }

    [Fact]
    public async Task Entry_larger_than_the_limit_is_kept_alone()
    {
        var cache = new ImageCache(directory.Path, 10, clock);
        await cache.WriteAsync("small.jpg", new byte[5], Ct);

        await cache.WriteAsync("big.jpg", new byte[50], Ct);

        Assert.True(cache.Contains("big.jpg"));
        Assert.False(cache.Contains("small.jpg"));
    }

    [Fact]
    public async Task File_deleted_behind_the_cache_is_forgotten()
    {
        var cache = new ImageCache(directory.Path, 1000, clock);
        await cache.WriteAsync("x/y.jpg", new byte[5], Ct);
        File.Delete(Path.Combine(directory.Path, "x", "y.jpg"));

        Assert.False(cache.TryGetPath("x/y.jpg", out _));
        Assert.False(cache.Contains("x/y.jpg"));
        Assert.Equal(0, cache.TotalBytes);
    }

    [Theory]
    [InlineData("../escape.jpg")]
    [InlineData("/abs.jpg")]
    [InlineData("a\\b.jpg")]
    [InlineData("")]
    public async Task Unsafe_keys_are_rejected(string key) =>
        await Assert.ThrowsAsync<ArgumentException>(() => new ImageCache(directory.Path, 10, clock).WriteAsync(key, new byte[1], Ct));

    public void Dispose() => directory.Dispose();
}
