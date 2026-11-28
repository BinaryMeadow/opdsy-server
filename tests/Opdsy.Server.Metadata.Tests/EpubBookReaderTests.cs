using System.Text;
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
    public async Task Generated_placeholder_covers_are_treated_as_no_cover()
    {
        var path = directory.Combine("placeholder.epub");
        var builder = EpubBuilder.Epub2();
        builder.Cover = TestImages.CalibrePlaceholder();
        builder.WriteTo(path);

        var result = await reader.ReadAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(builder.Title, result.Metadata.Title);
        Assert.Null(result.Cover);
        Assert.Null(await reader.ReadCoverAsync(path, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("Images/Jacket%20Art.jpg", "Images/Jacket Art.jpg", 300, 450, "", true)]
    [InlineData("Images/art.jpg", "Images/art.jpg", 450, 300, "", false)]
    [InlineData("Images/art.jpg", "Images/art.jpg", 300, 450, "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty more", false)]
    public async Task Undeclared_covers_come_from_an_image_only_first_page(string src, string entry, int width, int height, string text, bool found)
    {
        var path = directory.Combine("undeclared.epub");
        var builder = EpubBuilder.Epub2();
        builder.RawOpf = UndeclaredCoverOpf($"""<item id="art" href="{src}" media-type="image/jpeg"/>""");
        builder.ExtraEntries.Add(("OEBPS/Text/front.xhtml", Encoding.UTF8.GetBytes($"""<html xmlns="http://www.w3.org/1999/xhtml"><head><title>Front</title></head><body><p>{text}</p><img src="../{src}" alt="Cover"/></body></html>""")));
        builder.ExtraEntries.Add(($"OEBPS/{entry}", TestImages.Png(width, height)));
        builder.WriteTo(path);

        var cover = await reader.ReadCoverAsync(path, TestContext.Current.CancellationToken);

        (int, int)? expected = found ? (width, height) : null;
        Assert.Equal(expected, cover is null ? null : TestImages.Measure(cover));
    }

    [Fact]
    public async Task Undeclared_covers_fall_back_to_an_image_named_cover()
    {
        var path = directory.Combine("named.epub");
        var builder = EpubBuilder.Epub2();
        builder.RawOpf = UndeclaredCoverOpf("""<item id="i1" href="images/cover.jpg" media-type="image/jpeg"/>""");
        builder.ExtraEntries.Add(("OEBPS/Text/front.xhtml", Encoding.UTF8.GetBytes("""<html xmlns="http://www.w3.org/1999/xhtml"><head><title>Front</title></head><body><p>Chapter one begins.</p></body></html>""")));
        builder.ExtraEntries.Add(("OEBPS/images/cover.jpg", TestImages.Png(320, 480)));
        builder.WriteTo(path);

        var cover = await reader.ReadCoverAsync(path, TestContext.Current.CancellationToken);

        Assert.NotNull(cover);
        Assert.Equal((320, 480), TestImages.Measure(cover));
    }

    private static string UndeclaredCoverOpf(string imageItem) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <package xmlns="http://www.idpf.org/2007/opf" version="2.0" unique-identifier="bookid">
          <metadata xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>Undeclared</dc:title><dc:identifier id="bookid">x</dc:identifier><dc:language>en</dc:language></metadata>
          <manifest>
            <item id="front" href="Text/front.xhtml" media-type="application/xhtml+xml"/>
            <item id="chapter1" href="chapter1.xhtml" media-type="application/xhtml+xml"/>
            <item id="ncx" href="toc.ncx" media-type="application/x-dtbncx+xml"/>
            {imageItem}
          </manifest>
          <spine toc="ncx"><itemref idref="front"/><itemref idref="chapter1"/></spine>
        </package>
        """;

    [Fact]
    public async Task Malformed_table_of_contents_does_not_hide_the_package_metadata()
    {
        var builder = EpubBuilder.Epub2();
        builder.Title = "A Murder of Clones";
        builder.Authors.Clear();
        builder.Authors.Add(new EpubAuthor("Kristine Kathryn Rusch"));
        builder.RawNcx = """
            <?xml version="1.0" encoding="UTF-8"?>
            <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1">
              <navMap><navPoint id="n1" playOrder="1"><navLabel><text>Clones & Copies</text></navLabel><content src="chapter1.xhtml"/></navPoint></navMap>
            </ncx>
            """;

        var result = await ReadAsync(builder);

        Assert.Equal("A Murder of Clones", result.Metadata.Title);
        Assert.Equal("Kristine Kathryn Rusch", result.Metadata.GetAuthors().Single().Name);
    }

    [Fact]
    public async Task Incomplete_table_of_contents_does_not_hide_the_package_metadata()
    {
        var builder = EpubBuilder.Epub2();
        builder.RawNcx = """
            <?xml version="1.0" encoding="UTF-8"?>
            <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1">
              <head><meta name="dtb:uid" content="book"/></head>
              <navMap>
                <navPoint id="n1" playOrder="0" class="chapter"><navLabel><text>Cover</text></navLabel></navPoint>
                <navPoint id="n2" playOrder="1" class="chapter"><navLabel><text>Chapter 1</text></navLabel><content src="chapter1.xhtml"/></navPoint>
              </navMap>
            </ncx>
            """;

        var result = await ReadAsync(builder);

        Assert.Equal(builder.Title, result.Metadata.Title);
        Assert.Equal("Jane Writer", result.Metadata.GetAuthors().Single().Name);
    }

    [Fact]
    public async Task Duplicate_manifest_items_do_not_hide_the_package_metadata()
    {
        var builder = EpubBuilder.Epub2();
        const string ncx = """<item id="ncx" href="toc.ncx" media-type="application/x-dtbncx+xml"/>""";
        builder.RawOpf = builder.Opf().Replace(ncx, ncx + """<item id="ncx" href="toc2.ncx" media-type="application/x-dtbncx+xml"/>""", StringComparison.Ordinal);

        var result = await ReadAsync(builder);

        Assert.Equal(builder.Title, result.Metadata.Title);
        Assert.Equal("Jane Writer", result.Metadata.GetAuthors().Single().Name);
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

    [Fact]
    public async Task Epub3_page_list_sets_the_number_of_pages()
    {
        var builder = EpubBuilder.Epub3();
        builder.RawNav = """
            <?xml version="1.0" encoding="UTF-8"?>
            <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops">
              <head><title>Contents</title></head>
              <body>
                <nav epub:type="toc"><ol><li><a href="chapter1.xhtml">Chapter 1</a></li></ol></nav>
                <nav epub:type="page-list"><ol>
                  <li><a href="chapter1.xhtml#pii">ii</a></li>
                  <li><a href="chapter1.xhtml#p1">1</a></li>
                  <li><a href="chapter1.xhtml#p2">2</a></li>
                  <li><a href="chapter1.xhtml#p312">312</a></li>
                </ol></nav>
              </body>
            </html>
            """;

        var result = await ReadAsync(builder);

        Assert.Equal(312, result.Metadata.NumberOfPages);
    }

    [Fact]
    public async Task Epub2_ncx_page_list_without_numbers_counts_the_entries()
    {
        var builder = EpubBuilder.Epub2();
        builder.RawNcx = """
            <?xml version="1.0" encoding="UTF-8"?>
            <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1">
              <head><meta name="dtb:uid" content="book"/></head>
              <navMap><navPoint id="n1" playOrder="1"><navLabel><text>Chapter 1</text></navLabel><content src="chapter1.xhtml"/></navPoint></navMap>
              <pageList>
                <pageTarget id="p1" type="front" value="1" playOrder="2"><navLabel><text>i</text></navLabel><content src="chapter1.xhtml#a"/></pageTarget>
                <pageTarget id="p2" type="front" value="2" playOrder="3"><navLabel><text>ii</text></navLabel><content src="chapter1.xhtml#b"/></pageTarget>
                <pageTarget id="p3" type="front" value="3" playOrder="4"><navLabel><text>iii</text></navLabel><content src="chapter1.xhtml#c"/></pageTarget>
              </pageList>
            </ncx>
            """;

        var result = await ReadAsync(builder);

        Assert.Equal(3, result.Metadata.NumberOfPages);
    }

    [Fact]
    public async Task Words_in_the_reading_order_are_counted()
    {
        var builder = EpubBuilder.Epub3();
        builder.Body = "It's a well-known truth, universally acknowledged & true. 1939";

        var result = await ReadAsync(builder);

        Assert.Null(result.Metadata.NumberOfPages);
        Assert.Equal(8, result.Metadata.WordCount);
    }

    private async Task<BookReadResult> ReadAsync(EpubBuilder builder)
    {
        var path = builder.WriteTo(directory.Combine(Guid.NewGuid().ToString("N") + ".epub"));
        return await reader.ReadAsync(path, TestContext.Current.CancellationToken);
    }

    public void Dispose() => directory.Dispose();
}
