using Opdsy.Server.Metadata.FictionBook;
using Opdsy.Server.Metadata.Mobi;
using Opdsy.Server.Metadata.Pdf;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class DocumentReaderTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TestDirectory directory = new("opdsy-documents-");

    [Fact]
    public async Task Pdf_info_dictionary_page_count_and_rendered_cover_are_read()
    {
        var builder = new PdfBuilder { Subject = "A plain summary.", Keywords = "alpha, beta" };
        var path = builder.WriteTo(directory.Combine("doc.pdf"));
        var reader = new PdfBookReader();

        var result = await reader.ReadAsync(path, Ct);

        Assert.Equal(MediaTypes.Pdf, reader.GetMediaType(path));
        Assert.Equal("A Test Document", result.Metadata.Title);
        Assert.Equal(["Pat Author"], result.Metadata.GetAuthors().Select(a => a.Name));
        Assert.Equal("<p>A plain summary.</p>", result.Metadata.Description);
        Assert.Equal(["alpha", "beta"], result.Metadata.Subjects.Select(s => s.Name));
        Assert.Equal(new DateOnly(2020, 1, 2), result.Metadata.Published);
        Assert.Equal(3, result.Metadata.NumberOfPages);
        Assert.NotNull(result.Cover);
        Assert.Equal((PdfBookReader.CoverWidth, 1600), TestImages.Measure(result.Cover));
        Assert.Equal([0xFF, 0xD8], result.Cover[..2]);
        Assert.NotNull(await reader.ReadCoverAsync(path, Ct));
    }

    [Fact]
    public async Task Pdf_xmp_metadata_takes_precedence()
    {
        var builder = new PdfBuilder { Xmp = PdfBuilder.XmpPacket("Xmp Title", "Xavier Xmp", "From XMP.") };
        var path = builder.WriteTo(directory.Combine("xmp.pdf"));

        var result = await new PdfBookReader().ReadAsync(path, Ct);

        Assert.Equal("Xmp Title", result.Metadata.Title);
        Assert.Equal(["Xavier Xmp"], result.Metadata.GetAuthors().Select(a => a.Name));
        Assert.Equal("<p>From XMP.</p>", result.Metadata.Description);
        Assert.Equal("fr", result.Metadata.Language);
    }

    [Fact]
    public async Task Very_tall_pdf_pages_are_rendered_by_height()
    {
        var path = new PdfBuilder { Width = 100, Height = 1000, Pages = 1 }.WriteTo(directory.Combine("tall.pdf"));

        var cover = await new PdfBookReader().ReadCoverAsync(path, Ct);

        Assert.Equal(PdfBookReader.CoverWidth, TestImages.Measure(cover!).Height);
    }

    [Fact]
    public async Task Oversized_pdf_is_not_rendered()
    {
        var path = new PdfBuilder().WriteTo(directory.Combine("big.pdf"));

        var result = await new PdfBookReader(new FormatLimits { MaxPdfRenderBytes = 10 }).ReadAsync(path, Ct);

        Assert.Null(result.Cover);
        Assert.Equal(3, result.Metadata.NumberOfPages);
    }

    [Fact]
    public async Task Corrupt_pdf_raises_invalid_book()
    {
        var garbage = HostileFormats.WriteTo(directory.Combine("garbage.pdf"), HostileFormats.Garbage());
        var reader = new PdfBookReader();

        await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(garbage, Ct));
        Assert.Null(await reader.ReadCoverAsync(garbage, Ct));
    }

    [Theory]
    [InlineData(".mobi", MediaTypes.Mobi)]
    [InlineData(".azw", MediaTypes.Kindle)]
    [InlineData(".azw3", MediaTypes.Kindle)]
    public async Task Mobi_exth_metadata_and_cover_are_read(string extension, string mediaType)
    {
        var path = MobiBuilder.Standard().WriteTo(directory.Combine("book" + extension));
        var reader = new MobiBookReader();

        var result = await reader.ReadAsync(path, Ct);
        var metadata = result.Metadata;

        Assert.Equal(mediaType, reader.GetMediaType(path));
        Assert.Equal("The Updated Title", metadata.Title);
        Assert.Equal(["Mo Writer"], metadata.GetAuthors().Select(a => a.Name));
        Assert.Equal("Kindle Press", metadata.Publisher);
        Assert.Equal("<p>A <b>bold</b> tale.</p>", metadata.Description);
        Assert.Contains(new BookIdentifier("9780000000002", "isbn"), metadata.Identifiers);
        Assert.Equal(["Mystery", "Crime"], metadata.Subjects.Select(s => s.Name));
        Assert.Equal(new DateOnly(2019, 5, 6), metadata.Published);
        Assert.Equal("en-GB", metadata.Language);
        Assert.Equal((200, 300), TestImages.Measure(result.Cover!));
        Assert.NotNull(await reader.ReadCoverAsync(path, Ct));
    }

    [Fact]
    public async Task Mobi_words_are_counted()
    {
        var path = new MobiBuilder { Text = "<p>Hello from a <i>MOBI</i> book.</p>" }.WriteTo(directory.Combine("words.mobi"));

        var result = await new MobiBookReader().ReadAsync(path, Ct);

        Assert.Equal(5, result.Metadata.WordCount);
    }

    [Fact]
    public async Task Mobi_without_exth_falls_back_to_full_name()
    {
        var path = new MobiBuilder { Locale = 0 }.WriteTo(directory.Combine("bare.mobi"));

        var result = await new MobiBookReader().ReadAsync(path, Ct);

        Assert.Equal("A Mobi Book", result.Metadata.Title);
        Assert.Null(result.Metadata.Language);
        Assert.Null(result.Cover);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(0x7F, null)]
    [InlineData(0x040C, "fr-FR")]
    [InlineData(0xFFFF, null)]
    public void Mobi_locale_maps_to_a_language(int locale, string? expected) =>
        Assert.Equal(expected, MobiMetadataMapper.Language(locale));

    [Fact]
    public async Task Corrupt_mobi_raises_invalid_book()
    {
        var valid = MobiBuilder.Standard().Build();
        var garbage = HostileFormats.WriteTo(directory.Combine("garbage.mobi"), HostileFormats.Garbage());
        var truncated = HostileFormats.WriteTo(directory.Combine("truncated.azw3"), HostileFormats.Truncate(valid, 0.1));
        var tiny = HostileFormats.WriteTo(directory.Combine("tiny.mobi"), [1, 2, 3]);
        var reader = new MobiBookReader();

        await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(garbage, Ct));
        await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(truncated, Ct));
        await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(tiny, Ct));
    }

    [Fact]
    public async Task Fb2_metadata_and_cover_are_read()
    {
        var path = TextBooks.WriteTo(directory.Combine("book.fb2"), TextBooks.Fb2(cover: TestImages.Png(30, 50)));
        var reader = new Fb2BookReader();

        var result = await reader.ReadAsync(path, Ct);
        var metadata = result.Metadata;

        Assert.Equal(MediaTypes.FictionBook, reader.GetMediaType(path));
        Assert.Equal("A FictionBook", metadata.Title);
        Assert.Contains(new BookContributor("Ivan P Petrov", ContributorRoles.Author, "Petrov, Ivan P"), metadata.Contributors);
        Assert.Contains(new BookContributor("Tess Lator", ContributorRoles.Translator, "Lator, Tess"), metadata.Contributors);
        Assert.Equal("<p>An <em>exciting</em> story.</p>", metadata.Description);
        Assert.Equal("ru", metadata.Language);
        Assert.Equal("Steppe Books", metadata.Publisher);
        Assert.Equal(new DateOnly(2018, 4, 1), metadata.Published);
        Assert.Contains(new BookSubject("sf_fantasy", null, "sf_fantasy"), metadata.Subjects);
        Assert.Contains(new BookSubject("quest"), metadata.Subjects);
        Assert.Equal(new BookSeries("Northern Tales", 3m), metadata.Series);
        Assert.Contains(metadata.Identifiers, i => i.Scheme == "isbn");
        Assert.Equal((30, 50), TestImages.Measure(result.Cover!));
        Assert.NotNull(await reader.ReadCoverAsync(path, Ct));
    }

    [Fact]
    public async Task Fb2_cover_over_the_limit_is_skipped()
    {
        var path = TextBooks.WriteTo(directory.Combine("big.fb2"), TextBooks.Fb2(cover: TestImages.Png(300, 300)));

        var result = await new Fb2BookReader(new FormatLimits { MaxCoverBytes = 100 }).ReadAsync(path, Ct);

        Assert.Null(result.Cover);
        Assert.Equal("A FictionBook", result.Metadata.Title);
    }

    [Fact]
    public async Task Fb2_hostile_and_corrupt_documents_raise_invalid_book()
    {
        var secret = directory.Combine("secret.txt");
        await File.WriteAllTextAsync(secret, "TOP-SECRET-VALUE", Ct);
        var entity = TextBooks.WriteTo(directory.Combine("xxe.fb2"), HostileFormats.Fb2WithEntity(secret));
        var truncated = TextBooks.WriteTo(directory.Combine("truncated.fb2"), TextBooks.Fb2()[..200]);
        var wrongRoot = TextBooks.WriteTo(directory.Combine("root.fb2"), "<html><description/></html>");
        var noDescription = TextBooks.WriteTo(directory.Combine("empty.fb2"), "<FictionBook><body/></FictionBook>");
        var garbage = HostileFormats.WriteTo(directory.Combine("garbage.fb2"), HostileFormats.Garbage());
        var reader = new Fb2BookReader();

        foreach (var path in new[] { entity, truncated, wrongRoot, noDescription, garbage })
        {
            await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(path, Ct));
        }

        await Assert.ThrowsAsync<InvalidBookException>(() => new Fb2BookReader(new FormatLimits { MaxEntryBytes = 10 }).ReadAsync(truncated, Ct));
    }

    [Fact]
    public async Task Fb2_annotation_scripts_are_removed()
    {
        var annotation = "<p>Fine<script>alert(1)</script></p><p><strong>Strong</strong></p>";
        var path = TextBooks.WriteTo(directory.Combine("xss.fb2"), TextBooks.Fb2(annotation: annotation));

        var result = await new Fb2BookReader().ReadAsync(path, Ct);

        Assert.DoesNotContain("script", result.Metadata.Description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<strong>Strong</strong>", result.Metadata.Description, StringComparison.Ordinal);
    }

    public void Dispose() => directory.Dispose();
}
