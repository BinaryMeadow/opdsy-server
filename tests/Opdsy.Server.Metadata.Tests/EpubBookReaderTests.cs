using Opdsy.Server.Metadata.Epub;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class EpubBookReaderTests : IDisposable
{
    private readonly TestDirectory directory = new("opdsy-epub-");
    private readonly EpubBookReader reader = new();

    [Fact]
    public async Task Epub3_metadata_is_extracted_with_refinements()
    {
        var builder = EpubBuilder.Epub3();
        builder.Title = "The Main Title";
        builder.Subtitle = "A Subtitle";
        builder.TitleSort = "Main Title, The";
        builder.Authors.Add(new EpubAuthor("John Second", "Second, John"));
        builder.Contributors.Add(new EpubAuthor("Ivy Illustrator", null, "ill"));
        builder.Language = "en-GB";
        builder.Publisher = "Test Press";
        builder.Description = "<p>Description</p>";
        builder.Date = "2021-05-04";
        builder.Isbn = "9780000000002";
        builder.Subjects.Add("Fiction");
        builder.Collection = ("The Saga", "2");

        var result = await ReadAsync(builder);
        var metadata = result.Metadata;

        Assert.Equal("The Main Title", metadata.Title);
        Assert.Equal("A Subtitle", metadata.Subtitle);
        Assert.Equal("Main Title, The", metadata.SortTitle);
        Assert.Equal(["Jane Writer", "John Second"], metadata.GetAuthors().Select(a => a.Name));
        Assert.Equal("Writer, Jane", metadata.GetAuthors().First().SortAs);
        Assert.Contains(metadata.Contributors, c => c.Name == "Ivy Illustrator" && c.Role == ContributorRoles.Illustrator);
        Assert.Equal("en-GB", metadata.Language);
        Assert.Equal("Test Press", metadata.Publisher);
        Assert.Equal("<p>Description</p>", metadata.Description);
        Assert.Equal(new DateOnly(2021, 5, 4), metadata.Published);
        Assert.Contains(metadata.Identifiers, i => i.Scheme == "isbn" && i.Value.Contains("9780000000002", StringComparison.Ordinal));
        Assert.Contains(metadata.Subjects, s => s.Name == "Fiction");
        Assert.Equal(new BookSeries("The Saga", 2m), metadata.Series);
    }

    [Fact]
    public async Task Epub2_metadata_is_extracted_with_calibre_series_and_cover()
    {
        var builder = EpubBuilder.Epub2().WithCover(300, 450);
        builder.Title = "Old Style";
        builder.TitleSort = "Old Style Sort";
        builder.Date = "1999";
        builder.Isbn = "9780000000019";
        builder.CalibreSeries = ("Calibre Series", "3.5");

        var result = await ReadAsync(builder);

        Assert.Equal("Old Style", result.Metadata.Title);
        Assert.Equal("Old Style Sort", result.Metadata.SortTitle);
        Assert.Equal("Writer, Jane", result.Metadata.GetAuthors().Single().SortAs);
        Assert.Equal(new DateOnly(1999, 1, 1), result.Metadata.Published);
        Assert.Equal(new BookSeries("Calibre Series", 3.5m), result.Metadata.Series);
        Assert.Contains(result.Metadata.Identifiers, i => string.Equals(i.Scheme, "isbn", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(result.Cover);
        Assert.Equal((300, 450), TestImages.Measure(result.Cover));
    }

    [Theory]
    [InlineData("9", 4.5)]
    [InlineData("0", null)]
    [InlineData("12", null)]
    [InlineData("high", null)]
    public async Task Calibre_rating_is_halved_onto_a_five_point_scale(string content, double? expected)
    {
        var builder = EpubBuilder.Epub2();
        builder.ExtraMetadata.Add($"<meta name=\"calibre:rating\" content=\"{content}\"/>");

        var result = await ReadAsync(builder);

        Assert.Equal(expected, result.Metadata.Rating?.Value);
        Assert.Equal(expected is null ? null : "Calibre", result.Metadata.Rating?.Source);
    }

    [Fact]
    public async Task Cover_can_be_read_on_its_own()
    {
        var path = directory.Combine("cover.epub");
        EpubBuilder.Epub3().WithCover(64, 96).WriteTo(path);

        var cover = await reader.ReadCoverAsync(path, TestContext.Current.CancellationToken);

        Assert.NotNull(cover);
        Assert.Equal((64, 96), TestImages.Measure(cover));
    }

    [Fact]
    public async Task Missing_metadata_yields_empty_fields()
    {
        var result = await ReadAsync(EpubBuilder.WithoutMetadata());

        Assert.Null(result.Metadata.Title);
        Assert.Empty(result.Metadata.GetAuthors());
        Assert.Null(result.Cover);
    }

    [Fact]
    public async Task External_entity_in_package_document_is_rejected_and_never_resolved()
    {
        var secret = directory.Combine("secret.txt");
        await File.WriteAllTextAsync(secret, "TOP-SECRET-VALUE", TestContext.Current.CancellationToken);
        var path = directory.Combine("xxe.epub");
        await File.WriteAllBytesAsync(path, HostileEpubs.ExternalEntityInOpf(secret), TestContext.Current.CancellationToken);

        var ex = await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(path, TestContext.Current.CancellationToken));

        Assert.DoesNotContain("TOP-SECRET-VALUE", ex.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task External_entity_in_container_is_rejected()
    {
        var path = directory.Combine("xxe-container.epub");
        await File.WriteAllBytesAsync(path, HostileEpubs.ExternalEntityInContainer("/etc/hosts"), TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Entity_expansion_is_rejected()
    {
        var path = directory.Combine("lol.epub");
        await File.WriteAllBytesAsync(path, HostileEpubs.EntityExpansion(), TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(path, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("malformed")]
    [InlineData("truncated")]
    [InlineData("no-container")]
    public async Task Broken_archives_are_rejected(string kind)
    {
        var bytes = kind switch
        {
            "malformed" => HostileEpubs.MalformedZip(),
            "truncated" => HostileEpubs.TruncatedZip(),
            _ => HostileEpubs.MissingContainer(),
        };
        var path = directory.Combine(kind + ".epub");
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(path, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("../../evil.txt")]
    [InlineData("/etc/evil.txt")]
    [InlineData("OEBPS/../../evil.txt")]
    [InlineData("C:/evil.txt")]
    [InlineData("OEBPS\\..\\evil.txt")]
    public async Task Traversal_entry_names_are_rejected(string entryName)
    {
        var path = directory.Combine("traversal.epub");
        await File.WriteAllBytesAsync(path, HostileEpubs.TraversalEntry(entryName), TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(path, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(directory.Path, "..", "evil.txt")));
    }

    [Fact]
    public async Task Book_without_package_document_is_rejected()
    {
        var builder = new EpubBuilder { RawContainer = EpubBuilder.ContainerXml.Replace("OEBPS/content.opf", "OEBPS/missing.opf", StringComparison.Ordinal) };

        await Assert.ThrowsAsync<InvalidBookException>(() => ReadAsync(builder));
    }

    [Fact]
    public async Task Container_without_rootfile_is_rejected()
    {
        var builder = new EpubBuilder { RawContainer = """<container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><rootfiles/></container>""" };

        await Assert.ThrowsAsync<InvalidBookException>(() => ReadAsync(builder));
    }

    [Fact]
    public void Registry_finds_reader_by_extension()
    {
        var registry = new BookReaderRegistry([reader]);

        Assert.True(registry.IsSupported("a/b/Book.EPUB"));
        Assert.False(registry.IsSupported("a/b/book.pdf"));
        Assert.True(registry.TryGet("x.epub", out var found));
        Assert.Same(reader, found);
        Assert.Equal("application/epub+zip", reader.GetMediaType("x.epub"));
    }

    private async Task<BookReadResult> ReadAsync(EpubBuilder builder)
    {
        var path = builder.WriteTo(directory.Combine(Guid.NewGuid().ToString("N") + ".epub"));
        return await reader.ReadAsync(path, TestContext.Current.CancellationToken);
    }

    public void Dispose() => directory.Dispose();
}
