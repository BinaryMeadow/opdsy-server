using Opdsy.Server.Metadata.Audio;
using Opdsy.Server.Metadata.Comics;
using Opdsy.Server.Metadata.FictionBook;
using Opdsy.Server.Metadata.Pdf;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class MetadataFileWriterTests : IDisposable
{
    private static readonly string[] Authors = ["Mary Shelley", "Percy Shelley"];
    private static readonly string[] Tags = ["Gothic", "Horror"];

    private readonly TestDirectory directory = new("opdsy-file-write-");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static BookMetadataUpdate Update => new()
    {
        Title = "Frankenstein",
        Authors = Authors,
        Description = "<p>A scientist creates life.</p>",
        Publisher = "Lackington",
        Published = new DateOnly(1818, 1, 1),
        Language = "en",
        Series = "Classics",
        SeriesPosition = 3,
        Tags = Tags,
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pdf_metadata_is_appended_and_read_back(bool withXmp)
    {
        var builder = new PdfBuilder { Title = "Old title", Author = "Old Author", Xmp = withXmp ? PdfBuilder.XmpPacket("Old title", "Old Author", "Old summary") : null };
        var path = builder.WriteTo(directory.Combine("book.pdf"));
        var original = await File.ReadAllBytesAsync(path, Ct);

        var written = await MetadataFileWriter.WriteAsync(path, Update, false, Ct);
        await MetadataFileWriter.WriteAsync(path, new BookMetadataUpdate { Title = "Frankenstein Again" }, false, Ct);

        var bytes = await File.ReadAllBytesAsync(path, Ct);
        Assert.Equal(original, bytes[..original.Length]);
        var result = await new PdfBookReader().ReadAsync(path, Ct);
        Assert.Equal("Frankenstein Again", result.Metadata.Title);
        Assert.Equal(Authors, result.Metadata.GetAuthors().Select(a => a.Name));
        Assert.Equal("<p>A scientist creates life.</p>", result.Metadata.Description);
        Assert.Equal(Tags, result.Metadata.Subjects.Select(s => s.Name));
        Assert.Equal(3, result.Metadata.NumberOfPages);
        Assert.Equal(withXmp, written.Contains("publisher"));
        Assert.Equal(withXmp ? "Lackington" : null, result.Metadata.Publisher);
        Assert.DoesNotContain("series", written);
    }

    [Fact]
    public async Task A_pdf_that_cannot_be_read_strictly_is_left_untouched()
    {
        var path = directory.Combine("broken.pdf");
        var bytes = new PdfBuilder().Build()[..^40];
        await File.WriteAllBytesAsync(path, bytes, Ct);

        await Assert.ThrowsAsync<InvalidBookException>(() => MetadataFileWriter.WriteAsync(path, Update, false, Ct));

        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Ct));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    [Fact]
    public async Task Cbz_comic_info_is_written_and_pages_are_kept()
    {
        var builder = ComicBuilder.WithPages(ComicFormat.Zip, "01.png", "02.png");
        builder.ComicInfo = ComicBuilder.ComicInfoXml("Old", "Old Series", "1", "Old Writer", "Old summary");
        var path = builder.WriteTo(directory.Combine("comic.cbz"));

        await MetadataFileWriter.WriteAsync(path, Update, false, Ct);

        var result = await new ComicArchiveReader().ReadAsync(path, Ct);
        Assert.Equal("Frankenstein", result.Metadata.Title);
        Assert.Equal(Authors, result.Metadata.GetAuthors().Select(a => a.Name));
        Assert.Equal("Classics", result.Metadata.Series?.Name);
        Assert.Equal(3m, result.Metadata.Series?.Position);
        Assert.Equal("Lackington", result.Metadata.Publisher);
        Assert.Equal(2, result.Metadata.NumberOfPages);
    }

    [Fact]
    public async Task Fb2_title_info_is_written()
    {
        var path = TextBooks.WriteTo(directory.Combine("book.fb2"), TextBooks.Fb2());

        await MetadataFileWriter.WriteAsync(path, Update, false, Ct);

        var metadata = (await new Fb2BookReader().ReadAsync(path, Ct)).Metadata;
        Assert.Equal("Frankenstein", metadata.Title);
        Assert.Equal(Authors, metadata.GetAuthors().Select(a => a.Name));
        Assert.Equal("<p>A scientist creates life.</p>", metadata.Description);
        Assert.Equal("Classics", metadata.Series?.Name);
        Assert.Equal("en", metadata.Language);
    }

    [Fact]
    public async Task Grouped_audio_tracks_keep_their_titles()
    {
        var path = new AudioBuilder { Title = "Chapter 1", Album = "Old", Artist = "Old Reader", TrackNumber = 1 }.WriteTo(directory.Combine("01.mp3"));

        await MetadataFileWriter.WriteAsync(path, Update, true, Ct);

        var metadata = (await new AudioBookReader().ReadAsync(path, Ct)).Metadata;
        Assert.Equal("Frankenstein", metadata.Title);
        Assert.Equal(Authors, metadata.GetAuthors().Select(a => a.Name));
        Assert.Equal("Classics", metadata.Series?.Name);
        Assert.Equal(1, metadata.Track?.Number);
        Assert.Equal("Chapter 1", new ATL.Track(path).Title);
    }

    [Theory]
    [InlineData("book.mobi", "Kindle")]
    [InlineData("comic.cbr", "CBZ")]
    [InlineData("notes.txt", "EPUB, CBZ")]
    public void Unsupported_files_explain_why(string name, string expected)
    {
        Assert.False(MetadataFileWriter.Supports(name));
        Assert.Contains(expected, MetadataFileWriter.UnsupportedReason([name]), StringComparison.Ordinal);
    }

    public void Dispose() => directory.Dispose();
}
