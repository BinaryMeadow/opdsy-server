using System.IO.Compression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Library.Pages;
using Opdsy.Server.Metadata;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class PageServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Widths_are_normalised_to_a_bounded_set()
    {
        Assert.Equal(160, PageService.NormaliseWidth(1));
        Assert.Equal(800, PageService.NormaliseWidth(1000));
        Assert.Equal(1080, PageService.NormaliseWidth(1080));
        Assert.Equal(2560, PageService.NormaliseWidth(int.MaxValue));
        Assert.True(PageService.IsPaged(MediaTypes.Pdf));
        Assert.False(PageService.IsPaged(MediaTypes.Epub));
    }

    [Fact]
    public async Task Non_solid_pages_are_streamed_by_entry_without_writing_files()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var builder = ComicBuilder.WithPages(ComicFormat.Zip, "02.png", "01.png", "10.png");
        builder.WriteTo(harness.Book("comic.cbz"));
        await harness.ScanAsync();
        var file = Assert.Single(await harness.FilesAsync());
        var service = harness.Services.GetRequiredService<PageService>();
        var before = Directory.GetFiles(harness.Scratch, "*", SearchOption.AllDirectories).Length;

        var pages = await service.GetPagesAsync(file.Id, Ct);
        var page = await service.GetPageAsync(file.Id, 1, null, Ct);

        Assert.Equal([41, 40, 42], pages!.Select(p => p.Width!.Value));
        Assert.Equal(builder.Entries[0].Data, page!.Data);
        Assert.Equal(("image/png", 40, 60), (page.MediaType, page.Width!.Value, page.Height!.Value));
        Assert.Equal(before, Directory.GetFiles(harness.Scratch, "*", SearchOption.AllDirectories).Length);
        Assert.False(Directory.Exists(Path.Combine(harness.Config, "cache", PageCache.DirectoryName)));
        var stored = await harness.QueryAsync(db => db.PageEntries.CountAsync(e => e.LibraryFileId == file.Id, Ct));
        Assert.Equal(3, stored);
        Assert.Null(await service.GetPageAsync(file.Id, 3, null, Ct));
        Assert.Null(await service.GetPageAsync(file.Id, -1, null, Ct));
    }

    [Fact]
    public async Task Resized_pages_are_cached_and_served_from_the_cache()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var builder = new ComicBuilder();
        builder.Entries.Add(("1.png", TestImages.Png(1000, 1500)));
        builder.Entries.Add(("2.png", TestImages.Png(100, 150)));
        var path = builder.WriteTo(harness.Book("big.cbz"));
        await harness.ScanAsync();
        var file = Assert.Single(await harness.FilesAsync());
        var service = harness.Services.GetRequiredService<PageService>();

        var first = await service.GetPageAsync(file.Id, 0, 700, Ct);
        var replacement = new ComicBuilder();
        replacement.Entries.Add(("1.png", TestImages.Png(1000, 1000)));
        replacement.Entries.Add(("2.png", TestImages.Png(100, 100)));
        replacement.WriteTo(path);
        File.SetLastWriteTimeUtc(path, file.LastModified.UtcDateTime);
        var second = await service.GetPageAsync(file.Id, 0, 700, Ct);
        var small = await service.GetPageAsync(file.Id, 1, 700, Ct);

        Assert.Equal((640, 960), (first!.Width!.Value, first.Height!.Value));
        Assert.Equal((640, 960), TestImages.Measure(first.Data));
        Assert.Equal(first.Data, second!.Data);
        Assert.Equal(100, small!.Width);
        var cached = Directory.GetFiles(Path.Combine(harness.Config, "cache", PageCache.DirectoryName), "*-w640.page", SearchOption.AllDirectories);
        Assert.Single(cached);
    }

    [Fact]
    public async Task Cached_pages_can_be_streamed_from_disk()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var builder = new ComicBuilder();
        builder.Entries.Add(("1.png", TestImages.Png(1000, 1500)));
        builder.WriteTo(harness.Book("big.cbz"));
        await harness.ScanAsync();
        var file = Assert.Single(await harness.FilesAsync());
        var service = harness.Services.GetRequiredService<PageService>();

        var buffered = await service.GetPageAsync(file.Id, 0, 700, Ct);
        var streamed = await service.GetPageAsync(file.Id, 0, 700, compatible: false, preferStream: true, Ct);
        var uncached = await service.GetPageAsync(file.Id, 0, null, compatible: false, preferStream: true, Ct);

        await using var content = streamed!.Content!;
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, Ct);
        Assert.Equal(buffered!.Data, copy.ToArray());
        Assert.Equal((buffered.MediaType, 640, 960), (streamed.MediaType, streamed.Width!.Value, streamed.Height!.Value));
        Assert.Null(uncached!.Content);
        Assert.Equal(builder.Entries[0].Data, uncached.Data);
    }

    [Fact]
    public async Task Page_listings_are_remembered_between_requests()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        ComicBuilder.WithPages(ComicFormat.Zip, "1.png", "2.png").WriteTo(harness.Book("c.cbz"));
        await harness.ScanAsync();
        var file = Assert.Single(await harness.FilesAsync());
        var service = harness.Services.GetRequiredService<PageService>();
        Assert.Equal(2, (await service.GetPagesAsync(file.Id, Ct))!.Count);

        await harness.QueryAsync(db => db.PageEntries.Where(e => e.LibraryFileId == file.Id).ExecuteDeleteAsync(Ct));

        Assert.Equal(2, (await service.GetPagesAsync(file.Id, Ct))!.Count);
        Assert.NotNull(await service.GetPageAsync(file.Id, 1, null, Ct));
        Assert.Equal(0, await harness.QueryAsync(db => db.PageEntries.CountAsync(e => e.LibraryFileId == file.Id, Ct)));
    }

    [Fact]
    public async Task Compatible_pages_are_transcoded_once_and_cached()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var builder = new ComicBuilder();
        builder.Entries.Add(("1.webp", TestImages.Webp(60, 90)));
        builder.Entries.Add(("2.png", TestImages.Png(40, 60)));
        builder.Entries.Add(("3.webp", TestImages.Webp(1000, 1500)));
        builder.Entries.Add(("4.webp", [1, 2, 3, 4]));
        builder.WriteTo(harness.Book("webp.cbz"));
        await harness.ScanAsync();
        var file = Assert.Single(await harness.FilesAsync());
        var service = harness.Services.GetRequiredService<PageService>();
        var cacheDirectory = Path.Combine(harness.Config, "cache", PageCache.DirectoryName);

        var original = await service.GetPageAsync(file.Id, 0, null, Ct);
        var first = await service.GetPageAsync(file.Id, 0, null, compatible: true, Ct);
        var second = await service.GetPageAsync(file.Id, 0, null, compatible: true, Ct);
        var png = await service.GetPageAsync(file.Id, 1, null, compatible: true, Ct);
        var resized = await service.GetPageAsync(file.Id, 2, 320, compatible: true, Ct);
        var broken = await service.GetPageAsync(file.Id, 3, null, compatible: true, Ct);

        Assert.False(file.HasUndecodablePages);
        Assert.Equal("image/webp", original!.MediaType);
        Assert.True(Metadata.Pages.PageImageProcessor.IsCompatible(first!.MediaType));
        Assert.Equal((60, 90), TestImages.Measure(first.Data));
        Assert.Equal(first.Data, second!.Data);
        Assert.Equal(first.MediaType, second.MediaType);
        Assert.Equal(builder.Entries[1].Data, png!.Data);
        Assert.True(Metadata.Pages.PageImageProcessor.IsCompatible(resized!.MediaType));
        Assert.Equal((320, 480), TestImages.Measure(resized.Data));
        Assert.Equal("image/webp", broken!.MediaType);
        Assert.Single(Directory.GetFiles(cacheDirectory, "*-c.page", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Comics_with_undecodable_pages_are_flagged()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        ComicBuilder.WithPages(ComicFormat.Zip, "1.png", "2.avif").WriteTo(harness.Book("avif.cbz"));
        ComicBuilder.WithPages(ComicFormat.Zip, "1.png", "2.jxl").WriteTo(harness.Book("jxl.cbz"));
        ComicBuilder.WithPages(ComicFormat.Zip, "1.png", "2.png").WriteTo(harness.Book("plain.cbz"));
        await harness.ScanAsync();

        var files = (await harness.FilesAsync()).ToDictionary(f => f.RelativePath, f => f.HasUndecodablePages);

        Assert.True(files["avif.cbz"]);
        Assert.True(files["jxl.cbz"]);
        Assert.False(files["plain.cbz"]);
        Assert.Equal(3, Scanning.BookExtractor.CurrentExtractionVersion);
    }

    [Fact]
    public async Task Solid_archives_use_a_bounded_page_cache_and_recover_from_eviction()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var builder = ComicBuilder.WithPages(ComicFormat.Rar, "1.png", "2.png", "3.png");
        builder.Solid = true;
        builder.WriteTo(harness.Book("solid.cbr"));
        await harness.ScanAsync();
        var file = Assert.Single(await harness.FilesAsync());
        var service = harness.Services.GetRequiredService<PageService>();
        var cacheDirectory = Path.Combine(harness.Config, "cache", PageCache.DirectoryName);

        var pages = await service.GetPagesAsync(file.Id, Ct);
        var cachedCount = Directory.GetFiles(cacheDirectory, "*.page", SearchOption.AllDirectories).Length;
        var fromCache = await service.GetPageAsync(file.Id, 2, null, Ct);
        harness.Services.GetRequiredService<PageCache>().Cache.RemovePrefix(file.Id + "/");
        var reExtracted = await service.GetPageAsync(file.Id, 1, null, Ct);

        Assert.Equal(3, pages!.Count);
        Assert.Equal(3, cachedCount);
        Assert.Equal(builder.Entries[2].Data, fromCache!.Data);
        Assert.Equal(builder.Entries[1].Data, reExtracted!.Data);
        Assert.True(await harness.QueryAsync(db => db.PageIndexes.AnyAsync(i => i.LibraryFileId == file.Id && i.IsSolid, Ct)));
    }

    [Fact]
    public async Task Changed_files_rebuild_the_index()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var path = ComicBuilder.WithPages(ComicFormat.Zip, "1.png").WriteTo(harness.Book("c.cbz"));
        await harness.ScanAsync();
        var file = Assert.Single(await harness.FilesAsync());
        var service = harness.Services.GetRequiredService<PageService>();
        Assert.Single((await service.GetPagesAsync(file.Id, Ct))!);

        ComicBuilder.WithPages(ComicFormat.Zip, "1.png", "2.png").WriteTo(path);
        await harness.QueryAsync(db => db.LibraryFiles.Where(f => f.Id == file.Id).ExecuteUpdateAsync(s => s.SetProperty(f => f.ContentHash, "changed"), Ct));

        Assert.Equal(2, (await service.GetPagesAsync(file.Id, Ct))!.Count);
        Assert.Equal(2, await harness.QueryAsync(db => db.PageEntries.CountAsync(e => e.LibraryFileId == file.Id, Ct)));
    }

    [Fact]
    public async Task Unavailable_and_unreadable_files_have_no_pages()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("book.epub");
        var path = ComicBuilder.WithPages(ComicFormat.Zip, "1.png").WriteTo(harness.Book("gone.cbz"));
        await harness.ScanAsync();
        var files = await harness.FilesAsync();
        var service = harness.Services.GetRequiredService<PageService>();
        var comic = files.Single(f => f.RelativePath == "gone.cbz");

        File.WriteAllBytes(path, [1, 2, 3]);
        await harness.QueryAsync(db => db.LibraryFiles.Where(f => f.Id == comic.Id).ExecuteUpdateAsync(s => s.SetProperty(f => f.ContentHash, "broken"), Ct));
        Assert.Null(await service.GetPagesAsync(comic.Id, Ct));
        Assert.Null(await service.GetPageAsync(comic.Id, 0, null, Ct));
        File.Delete(path);
        Assert.Null(await service.GetPagesAsync(comic.Id, Ct));
        Assert.Null(await service.GetPagesAsync(files.Single(f => f.RelativePath == "book.epub").Id, Ct));
        Assert.Null(await service.GetPageAsync(999, 0, null, Ct));
    }

    [Fact]
    public async Task Pdf_pages_are_rendered_once_and_cached()
    {
        Assert.SkipUnless(Metadata.Pages.PdfPageRenderer.IsSupported, "PDF rendering is not supported here.");
        await using var harness = await LibraryHarness.CreateAsync(s =>
        {
            s["Opdsy:Pages:PdfDpi"] = "72";
            s["Opdsy:Pages:PdfMaxWidth"] = "1024";
        });
        new PdfBuilder { Pages = 2, Width = 300, Height = 400 }.WriteTo(harness.Book("doc.pdf"));
        await harness.ScanAsync();
        var file = Assert.Single(await harness.FilesAsync());
        var service = harness.Services.GetRequiredService<PageService>();

        var pages = await service.GetPagesAsync(file.Id, Ct);
        var first = await service.GetPageAsync(file.Id, 1, null, Ct);
        var second = await service.GetPageAsync(file.Id, 1, null, Ct);
        var resized = await service.GetPageAsync(file.Id, 1, 160, Ct);

        Assert.Equal((300, 400), (pages![1].Width!.Value, pages[1].Height!.Value));
        Assert.Equal("image/jpeg", first!.MediaType);
        Assert.Equal(first.Data, second!.Data);
        Assert.Equal(160, resized!.Width);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(harness.Config, "cache", PageCache.DirectoryName), "*.page", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task Cover_cache_ignores_the_page_cache_directory()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var pages = harness.Services.GetRequiredService<PageCache>().Cache;
        await pages.WriteAsync("1/abc/0.page", new byte[100], Ct);
        var covers = harness.Services.GetRequiredService<Covers.ImageCache>();

        Assert.Equal(0, covers.TotalBytes);
        Assert.Equal(100, pages.TotalBytes);
        Assert.Equal(new byte[100], await pages.ReadAsync("1/abc/0.page", Ct));
        Assert.Null(await pages.ReadAsync("1/abc/missing.page", Ct));
    }

    [Fact]
    public void Large_stored_archives_are_listed_with_bounded_memory()
    {
        using var directory = new TestDirectory("opdsy-large-");
        const int pageCount = 16;
        const int pageBytes = 4 * 1024 * 1024;
        var entries = Enumerable.Range(0, pageCount).Select(i =>
        {
            var data = new byte[pageBytes];
            TestImages.Png(50 + i, 70).CopyTo(data, 0);
            return ($"{i:D2}.png", data);
        }).ToList();
        var path = directory.Combine("large.cbz");
        File.WriteAllBytes(path, ComicBuilder.Zip(entries, CompressionLevel.NoCompression));
        entries.Clear();
        var reader = new Metadata.Pages.ComicPageReader();

        var before = GC.GetAllocatedBytesForCurrentThread();
        var listing = reader.List(path, null, Ct);
        var listed = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        var page = reader.ReadPage(path, "07.png", Ct);
        var read = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(pageCount, listing.Pages.Count);
        Assert.Equal(57, listing.Pages[7].Width);
        Assert.Equal(pageBytes, page.Length);
        Assert.InRange(new FileInfo(path).Length, 64L * 1024 * 1024, 65L * 1024 * 1024);
        Assert.True(listed < 16L * 1024 * 1024, $"Listing allocated {listed} bytes.");
        Assert.True(read < 3L * pageBytes, $"Reading one page allocated {read} bytes.");
    }
}
