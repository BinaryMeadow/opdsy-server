using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Library.Covers;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class CoverTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Scan_stores_full_cover_and_thumbnails_with_dimensions()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub", new EpubBuilder().WithCover(1000, 1600));
        await harness.ScanAsync();
        var publication = (await harness.PublicationsAsync()).Single();
        var store = harness.Services.GetRequiredService<CoverStore>();

        var full = await store.OpenAsync(publication.Id, CoverStore.FullRel, Ct);
        var small = await store.OpenAsync(publication.Id, CoverStore.ThumbnailRel(256), Ct);
        var large = await store.OpenAsync(publication.Id, CoverStore.ThumbnailRel(512), Ct);

        Assert.Equal((1000, 1600), (full!.Width, full.Height));
        Assert.Equal((256, 410), (small!.Width, small.Height));
        Assert.Equal((512, 819), (large!.Width, large.Height));
        Assert.Equal((256, 410), TestImages.Measure(await File.ReadAllBytesAsync(small.FilePath, Ct)));
        Assert.StartsWith(Path.Combine(harness.Config, "cache"), small.FilePath, StringComparison.Ordinal);
        Assert.Null(await store.OpenAsync(publication.Id, "unknown", Ct));
    }

    [Fact]
    public async Task Evicted_cover_is_regenerated_from_the_book()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub", new EpubBuilder().WithCover(300, 300));
        await harness.ScanAsync();
        var publication = (await harness.PublicationsAsync()).Single();
        var cache = harness.Services.GetRequiredService<ImageCache>();
        cache.RemovePrefix(CoverStore.Prefix(publication.Identifier));

        var cover = await harness.Services.GetRequiredService<CoverStore>().OpenAsync(publication.Id, CoverStore.ThumbnailRel(256), Ct);

        Assert.NotNull(cover);
        Assert.True(File.Exists(cover.FilePath));
    }

    [Fact]
    public async Task Evicted_cover_for_a_vanished_book_is_unavailable()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub", new EpubBuilder().WithCover(300, 300));
        harness.AddBook("b.epub");
        await harness.ScanAsync();
        var publication = (await harness.PublicationsAsync()).Single(p => p.Title == "A Test Book");
        harness.Services.GetRequiredService<ImageCache>().RemovePrefix(CoverStore.Prefix(publication.Identifier));
        File.Delete(harness.Book("a.epub"));
        await harness.ScanAsync();

        Assert.Null(await harness.Services.GetRequiredService<CoverStore>().OpenAsync(publication.Id, CoverStore.FullRel, Ct));
    }

    [Fact]
    public async Task Removing_the_cover_from_a_book_removes_images()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub", new EpubBuilder { Body = "one" }.WithCover(300, 300));
        await harness.ScanAsync();

        harness.AddBook("a.epub", new EpubBuilder { Body = "two" });
        File.SetLastWriteTimeUtc(harness.Book("a.epub"), DateTime.UtcNow.AddMinutes(1));
        await harness.ScanAsync();

        Assert.Empty((await harness.PublicationsAsync()).Single().Images);
    }

    [Fact]
    public async Task Undecodable_cover_is_skipped()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub", new EpubBuilder { Cover = [1, 2, 3, 4, 5] });

        await harness.ScanAsync();

        Assert.Empty((await harness.PublicationsAsync()).Single().Images);
    }

    [Fact]
    public void Prefix_is_file_system_safe() =>
        Assert.Equal("covers/abc-123_x/", CoverStore.Prefix("urn:uuid:abc-123/x"));
}
