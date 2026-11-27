using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Metadata;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class FormatScanTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_supported_format_becomes_a_publication()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub");
        new PdfBuilder { Title = "Pdf Book" }.WriteTo(harness.Book("b.pdf"));
        MobiBuilder.Standard().WriteTo(harness.Book("c.azw3"));
        TextBooks.WriteTo(harness.Book("d.fb2"), TextBooks.Fb2(cover: TestImages.Png(20, 30)));
        TextBooks.WriteTo(harness.Book("e.md"), TextBooks.Markdown());
        TextBooks.WriteTo(harness.Book("f.txt"), TextBooks.PlainText());
        var comic = ComicBuilder.WithPages(ComicFormat.Zip, "1.png", "2.png");
        comic.ComicInfo = ComicBuilder.ComicInfoXml("Comic Book", "Comic Series", "1", "Cam Writer", "Summary");
        comic.WriteTo(harness.Book("g.cbz"));
        ComicBuilder.WithPages(ComicFormat.Tar, "1.png").WriteTo(harness.Book("h.cbt"));
        new AudioBuilder { Title = "Standalone", Album = "Standalone Audio", Artist = "Aud Author" }.WriteTo(harness.Book("i.mp3"));

        var result = await harness.ScanAsync();
        var publications = await harness.PublicationsAsync();

        Assert.Equal(0, result.Counters.Failed);
        Assert.Equal(9, publications.Count);
        Assert.Equal(
            ["application/epub+zip", MediaTypes.Pdf, MediaTypes.Kindle, MediaTypes.FictionBook, MediaTypes.Markdown, MediaTypes.PlainText, MediaTypes.ComicZip, MediaTypes.ComicTar, "audio/mpeg"],
            publications.SelectMany(p => p.Files).OrderBy(f => f.RelativePath, StringComparer.Ordinal).Select(f => f.MediaType));
        var pdf = publications.Single(p => p.Title == "Pdf Book");
        Assert.Equal(3, pdf.NumberOfPages);
        Assert.NotEmpty(pdf.Images);
        var comicPublication = publications.Single(p => p.Title == "Comic Book");
        Assert.Equal(2, comicPublication.NumberOfPages);
        Assert.Equal(["visual"], comicPublication.Accessibility!.AccessModes);
        Assert.Contains(comicPublication.Groups, g => g.Name == "The Long Arc" && g.Kind == CollectionKinds.StoryArc && g.Position == 2m);
        Assert.Equal("rtl", comicPublication.ReadingProgression);
        var audio = publications.Single(p => p.Title == "Standalone Audio");
        Assert.True(audio.Duration > 0);
        Assert.Equal(["auditory"], audio.Accessibility!.AccessModes);
        Assert.All(await harness.FilesAsync(), f => Assert.Equal(BookExtractor.CurrentExtractionVersion, f.ExtractionVersion));
    }

    [Theory]
    [InlineData("broken.epub")]
    [InlineData("broken.pdf")]
    [InlineData("broken.mobi")]
    [InlineData("broken.fb2")]
    [InlineData("broken.md")]
    [InlineData("broken.txt")]
    [InlineData("broken.cbz")]
    [InlineData("broken.cbr")]
    [InlineData("broken.cb7")]
    [InlineData("broken.cbt")]
    [InlineData("broken.m4b")]
    [InlineData("broken.mp3")]
    public async Task Corrupt_files_are_recorded_as_failures_without_stopping_the_scan(string name)
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("good.epub");
        HostileFormats.WriteTo(harness.Book(name), HostileFormats.Garbage());

        var result = await harness.ScanAsync();
        var files = await harness.FilesAsync();
        var scan = await harness.QueryAsync(db => db.LibraryScans.AsNoTracking().SingleAsync(Ct));

        Assert.Equal(ScanOutcome.Completed, result.Outcome);
        Assert.Equal(1, result.Counters.Failed);
        Assert.Equal(1, scan.FilesFailed);
        var broken = files.Single(f => f.RelativePath == name);
        Assert.NotNull(broken.ScanError);
        Assert.True(broken.ScanError.Length <= 500);
        Assert.Equal("broken", broken.Publication!.Title);
        Assert.Null(files.Single(f => f.RelativePath == "good.epub").ScanError);
    }

    [Fact]
    public async Task Zip_bomb_is_recorded_as_a_failure()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        HostileFormats.WriteTo(harness.Book("bomb.cbz"), HostileFormats.ZipBomb());

        var result = await harness.ScanAsync();
        var file = Assert.Single(await harness.FilesAsync());

        Assert.Equal(1, result.Counters.Failed);
        Assert.Contains("compression ratio", file.ScanError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Slow_extraction_times_out_and_is_recorded()
    {
        await using var harness = await LibraryHarness.CreateAsync(
            s => s["Opdsy:Formats:ExtractionTimeout"] = "00:00:01",
            decorate: inner => new SlowReader(inner),
            realTime: true);
        harness.AddBook("slow.epub");

        var result = await harness.ScanAsync();
        var file = Assert.Single(await harness.FilesAsync());

        Assert.Equal(1, result.Counters.Failed);
        Assert.Contains("took longer than", file.ScanError, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("slow", file.Publication!.Title);
    }

    [Fact]
    public async Task Only_ebooks_are_re_extracted_for_the_placeholder_cover_check()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("book.epub", new EpubBuilder { Title = "Ebook" });
        new PdfBuilder { Title = "Pdf Book" }.WriteTo(harness.Book("doc.pdf"));
        await harness.ScanAsync();
        await harness.QueryAsync(db => db.LibraryFiles.ExecuteUpdateAsync(s => s.SetProperty(f => f.ExtractionVersion, BookExtractor.EbookExtractionVersion - 1), Ct));

        var result = await harness.ScanAsync();

        Assert.Equal(1, result.Counters.Updated);
        var versions = (await harness.FilesAsync()).ToDictionary(f => f.RelativePath, f => f.ExtractionVersion);
        Assert.Equal(BookExtractor.CurrentExtractionVersion, versions["book.epub"]);
        Assert.Equal(BookExtractor.EbookExtractionVersion - 1, versions["doc.pdf"]);
    }

    [Fact]
    public async Task Files_from_an_older_extractor_are_re_extracted_on_the_next_scan()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("book.epub", new EpubBuilder { Title = "Original Title" });
        await harness.ScanAsync();
        await harness.QueryAsync(async db =>
        {
            await db.LibraryFiles.ExecuteUpdateAsync(s => s.SetProperty(f => f.ExtractionVersion, 0), Ct);
            return await db.Publications.ExecuteUpdateAsync(s => s.SetProperty(p => p.Title, "Stale Title"), Ct);
        });

        var result = await harness.ScanAsync();
        var publication = Assert.Single(await harness.PublicationsAsync());

        Assert.Equal(1, result.Counters.Updated);
        Assert.Equal("Original Title", publication.Title);
        Assert.Equal(BookExtractor.CurrentExtractionVersion, Assert.Single(await harness.FilesAsync()).ExtractionVersion);
        Assert.Equal(0, (await harness.ScanAsync()).Counters.Updated);
    }

    [Fact]
    public async Task Audiobook_directory_becomes_one_publication_ordered_by_track_then_name()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var cover = TestImages.Jpeg(50, 50);
        new AudioBuilder { Title = "Part Two", Album = "The Long Listen", Artist = "Lia Author", TrackNumber = 2 }.WriteTo(harness.Book("Lia Author/The Long Listen/b.mp3"));
        new AudioBuilder { Title = "Part One", Album = "The Long Listen", Artist = "Lia Author", TrackNumber = 1, Cover = cover }.WriteTo(harness.Book("Lia Author/The Long Listen/c.mp3"));
        new AudioBuilder { Title = "Untracked 10", Album = "The Long Listen" }.WriteTo(harness.Book("Lia Author/The Long Listen/z10.mp3"));
        new AudioBuilder { Title = "Untracked 9", Album = "The Long Listen" }.WriteTo(harness.Book("Lia Author/The Long Listen/z9.mp3"));
        new AudioBuilder { Title = "Single", Album = "Single File" }.WriteTo(harness.Book("Lia Author/Single.mp3"));

        var result = await harness.ScanAsync();
        var publications = await harness.PublicationsAsync();
        var book = publications.Single(p => p.Title == "The Long Listen");

        Assert.Equal(0, result.Counters.Failed);
        Assert.Equal(2, publications.Count);
        Assert.Equal(["c.mp3", "b.mp3", "z9.mp3", "z10.mp3"], book.Files.OrderBy(f => f.Position).Select(f => Path.GetFileName(f.RelativePath)));
        Assert.Equal("Lia Author", book.Contributors.Single().Contributor!.Name);
        Assert.True(book.Duration > 4);
        Assert.NotEmpty(book.Images);

        new AudioBuilder { Title = "Part Three", Album = "The Long Listen", TrackNumber = 3 }.WriteTo(harness.Book("Lia Author/The Long Listen/a.mp3"));
        await harness.ScanAsync();
        var updated = (await harness.PublicationsAsync()).Single(p => p.Title == "The Long Listen");

        Assert.Equal(2, (await harness.PublicationsAsync()).Count);
        Assert.Equal(["c.mp3", "b.mp3", "a.mp3", "z9.mp3", "z10.mp3"], updated.Files.OrderBy(f => f.Position).Select(f => Path.GetFileName(f.RelativePath)));
        Assert.Equal(book.Id, updated.Id);
        Assert.True(updated.Duration > book.Duration);
    }

    [Fact]
    public async Task Audiobook_tracks_moved_to_another_directory_form_a_new_book()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        new AudioBuilder { Title = "One", Album = "First", TrackNumber = 1 }.WriteTo(harness.Book("First/1.mp3"));
        new AudioBuilder { Title = "Two", Album = "First", TrackNumber = 2 }.WriteTo(harness.Book("First/2.mp3"));
        await harness.ScanAsync();

        Directory.CreateDirectory(harness.Book("Second"));
        File.Move(harness.Book("First/2.mp3"), harness.Book("Second/2.mp3"));
        await harness.ScanAsync();
        var publications = await harness.PublicationsAsync();

        Assert.Equal(2, publications.Count(p => p.Files.Count > 0));
        Assert.All(publications.Where(p => p.Files.Count > 0), p => Assert.Single(p.Files));
    }

    [Fact]
    public async Task Html_descriptions_are_sanitised_before_storage_and_overrides_are_sanitised()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("xss.epub", new EpubBuilder { Title = "Xss", Description = HostileFormats.XssDescription });
        await harness.ScanAsync();
        var publication = Assert.Single(await harness.PublicationsAsync());

        Assert.DoesNotContain("<script", publication.Description, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onerror", publication.Description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Safe text", publication.Description, StringComparison.Ordinal);

        await using var scope = harness.Services.CreateAsyncScope();
        var overrides = scope.ServiceProvider.GetRequiredService<MetadataOverrideService>();
        await overrides.SetAsync(publication.Id, new MetadataOverride { Description = "<p>Edited<script>x()</script></p>" }, Ct);
        var edited = Assert.Single(await harness.PublicationsAsync());

        Assert.Equal("<p>Edited</p>", edited.Description);
    }

    [Fact]
    public void Format_options_are_validated_and_converted_to_limits()
    {
        var options = new LibraryOptions { BooksDirectory = "/srv/books" };
        options.Formats.ExtractionTimeout = TimeSpan.Zero;
        options.Formats.MaxArchiveEntries = 0;
        options.Formats.MaxEntryMegabytes = 0;

        var result = new LibraryOptionsValidator().Validate(null, options);

        Assert.Contains("ExtractionTimeout", result.FailureMessage, StringComparison.Ordinal);
        Assert.Contains("MaxArchiveEntries", result.FailureMessage, StringComparison.Ordinal);
        Assert.Contains("MaxEntryMegabytes", result.FailureMessage, StringComparison.Ordinal);
        var limits = new FormatOptions { MaxEntryMegabytes = 3, MaxCompressionRatio = 7 }.ToLimits();
        Assert.Equal(3 * FormatLimits.Megabyte, limits.MaxEntryBytes);
        Assert.Equal(7, limits.MaxCompressionRatio);
    }

    private sealed class SlowReader(IBookReader inner) : IBookReader
    {
        public IReadOnlyCollection<string> Extensions => inner.Extensions;

        public string GetMediaType(string path) => inner.GetMediaType(path);

        public async Task<BookReadResult> ReadAsync(string path, CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            return await inner.ReadAsync(path, cancellationToken);
        }

        public Task<byte[]?> ReadCoverAsync(string path, CancellationToken cancellationToken) => inner.ReadCoverAsync(path, cancellationToken);
    }
}
