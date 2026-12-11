using Opdsy.Server.Metadata.Epub;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class FormatHelperTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TestDirectory directory = new("opdsy-helpers-");

    [Fact]
    public void Html_descriptions_are_sanitised()
    {
        var result = DescriptionSanitiser.Sanitise(HostileFormats.XssDescription);

        Assert.NotNull(result);
        Assert.Contains("Safe text", result, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onerror", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", result, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData("<script>alert(1)</script>", null)]
    [InlineData("<p>Hi <a href=\"https://example.com\" target=\"_blank\">there</a></p>", "<p>Hi <a href=\"https://example.com\">there</a></p>")]
    public void Sanitise_cases(string? input, string? expected) => Assert.Equal(expected, DescriptionSanitiser.Sanitise(input));

    [Theory]
    [InlineData(null, null)]
    [InlineData("One\n\nTwo  lines", "<p>One</p><p>Two lines</p>")]
    [InlineData("5 < 6 & 7 > 3", "<p>5 &lt; 6 &amp; 7 &gt; 3</p>")]
    public void Plain_text_is_encoded(string? input, string? expected) => Assert.Equal(expected, DescriptionSanitiser.FromPlainText(input));

    [Theory]
    [InlineData("<b>#1 Bestseller</b>\n\nA theme park.", "<p><b>#1 Bestseller</b></p><p>A theme park.</p>")]
    [InlineData("<p>One</p><script>bad()</script><p>Two</p>", "<p>One</p><p>Two</p>")]
    public void Html_in_plain_text_sources_is_kept_as_formatting(string input, string expected) => Assert.Equal(expected, DescriptionSanitiser.FromPlainText(input));

    [Theory]
    [InlineData("See [Jurassic Park](https://openlibrary.org/works/OL46881W) by **Crichton**.", "<p>See <a href=\"https://openlibrary.org/works/OL46881W\">Jurassic Park</a> by <strong>Crichton</strong>.</p>")]
    [InlineData("[Bad](javascript:alert(1)) <script>x()</script>", "<p><a>Bad</a> &lt;script&gt;x()&lt;/script&gt;</p>")]
    [InlineData("Also contained in:\r\n[Congo](https://openlibrary.org/works/OL8475707W)\r\n[World](https://openlibrary.org/works/OL14950507W)", "<p>Also contained in:<br>\n<a href=\"https://openlibrary.org/works/OL8475707W\">Congo</a><br>\n<a href=\"https://openlibrary.org/works/OL14950507W\">World</a></p>")]
    [InlineData("<b>Already HTML</b>", "<p><b>Already HTML</b></p>")]
    [InlineData("  ", null)]
    public void Markdown_is_rendered_as_formatting(string input, string? expected) => Assert.Equal(expected, DescriptionSanitiser.FromMarkdown(input));

    [Theory]
    [InlineData("<p>One</p><p>Two<br>Three</p><script>bad()</script>", "One Two Three")]
    [InlineData("<style>p{}</style>&amp; more", "& more")]
    [InlineData("", null)]
    public void Html_is_flattened_to_plain_text(string input, string? expected) => Assert.Equal(expected, DescriptionSanitiser.ToPlainText(input));

    [Fact]
    public void Very_long_descriptions_are_truncated()
    {
        var input = new string('a', DescriptionSanitiser.MaxInputLength + 100);

        Assert.True(DescriptionSanitiser.Sanitise(input)!.Length <= DescriptionSanitiser.MaxInputLength);
        Assert.True(DescriptionSanitiser.ToPlainText(input)!.Length <= DescriptionSanitiser.MaxInputLength);
        Assert.True(DescriptionSanitiser.FromPlainText(input)!.Length <= DescriptionSanitiser.MaxInputLength + 7);
    }

    [Fact]
    public void Natural_sort_orders_numbers_by_value()
    {
        string?[] input = ["page10.png", "Page2.png", "page1.png", "page01.png", null, "page1a.png", "a", "page"];

        var sorted = input.Order(NaturalSortComparer.Instance).ToList();

        Assert.Equal([null, "a", "page", "page1.png", "page1a.png", "page01.png", "Page2.png", "page10.png"], sorted);
        Assert.Equal(0, NaturalSortComparer.Instance.Compare("x", new string('x', 1)));
    }

    [Fact]
    public void Limited_stream_throws_when_the_limit_is_exceeded()
    {
        using var source = new MemoryStream(new byte[100]);

        Assert.Throws<InvalidBookException>(() => LimitedReadStream.ReadAll(source, 50));
        Assert.Equal(100, LimitedReadStream.ReadAll(new MemoryStream(new byte[100]), 100).Length);
    }

    [Fact]
    public async Task Limited_stream_supports_async_reads_and_rejects_writes()
    {
        await using var limited = new LimitedReadStream(new MemoryStream(new byte[10]), 5);
        var buffer = new byte[4];

        Assert.Equal(4, await limited.ReadAsync(buffer, Ct));
        Assert.Equal(4, limited.Position);
        Assert.True(limited.CanRead);
        Assert.False(limited.CanSeek);
        Assert.False(limited.CanWrite);
        Assert.Throws<NotSupportedException>(() => limited.Length);
        Assert.Throws<NotSupportedException>(() => limited.Position = 0);
        Assert.Throws<NotSupportedException>(() => limited.Seek(0, SeekOrigin.Begin));
        Assert.Throws<NotSupportedException>(() => limited.SetLength(1));
        Assert.Throws<NotSupportedException>(() => limited.Write(buffer, 0, 1));
        await limited.FlushAsync(Ct);
        await Assert.ThrowsAsync<InvalidBookException>(() => limited.ReadAsync(buffer, 0, 4, Ct));
    }

    [Fact]
    public void Archive_guard_applies_entry_and_ratio_limits()
    {
        var limits = new FormatLimits { MaxEntryBytes = 10 * FormatLimits.Megabyte };

        Assert.Throws<InvalidBookException>(() => ArchiveGuard.CheckEntry(11 * FormatLimits.Megabyte, 5 * FormatLimits.Megabyte, limits));
        Assert.Throws<InvalidBookException>(() => ArchiveGuard.CheckEntry(5 * FormatLimits.Megabyte, 1000, limits));
        ArchiveGuard.CheckEntry(500_000, 10, limits);
        ArchiveGuard.CheckEntry(5 * FormatLimits.Megabyte, 0, limits);
        Assert.Equal(1000, ArchiveGuard.ReadLimit(1000, 0, 5000, limits));
        Assert.Equal(5000, ArchiveGuard.ReadLimit(0, 0, 5000, limits));
        Assert.Equal(FormatLimits.Megabyte, ArchiveGuard.ReadLimit(0, 10, 10 * FormatLimits.Megabyte, limits));
    }

    [Fact]
    public async Task Epub_accessibility_collections_and_progression_are_read()
    {
        var builder = EpubBuilder.Epub3();
        builder.PageProgression = "rtl";
        builder.ExtraMetadata.AddRange(
        [
            "<meta property=\"schema:accessMode\">textual</meta>",
            "<meta property=\"schema:accessMode\">visual</meta>",
            "<meta property=\"schema:accessMode\">invented</meta>",
            "<meta property=\"schema:accessModeSufficient\">textual,visual</meta>",
            "<meta property=\"schema:accessModeSufficient\">textual</meta>",
            "<meta property=\"schema:accessibilityFeature\">structuralNavigation</meta>",
            "<meta property=\"schema:accessibilityFeature\">alternativeText</meta>",
            "<meta property=\"schema:accessibilityHazard\">none</meta>",
            "<meta property=\"schema:accessibilitySummary\">Fully accessible.</meta>",
            "<meta property=\"dcterms:conformsTo\">EPUB Accessibility 1.1 - WCAG 2.1 Level AA</meta>",
            "<meta property=\"a11y:certifiedBy\">Test Certifier</meta>",
            "<meta property=\"a11y:certifierCredential\">Gold</meta>",
            "<meta property=\"a11y:certifierReport\">https://example.com/report</meta>",
            "<link rel=\"dcterms:conformsTo\" href=\"http://www.idpf.org/epub/a11y/accessibility-20170105.html#wcag-aa\"/>",
            "<meta property=\"belongs-to-collection\" id=\"c1\">Classics</meta>",
            "<meta refines=\"#c1\" property=\"collection-type\">set</meta>",
            "<meta refines=\"#c1\" property=\"group-position\">7</meta>",
        ]);
        var path = builder.WriteTo(directory.Combine("a11y.epub"));

        var metadata = (await new EpubBookReader().ReadAsync(path, Ct)).Metadata;
        var a11y = metadata.Accessibility!;

        Assert.Equal(ReadingProgressions.RightToLeft, metadata.ReadingProgression);
        Assert.Equal(["textual", "visual"], a11y.AccessModes);
        Assert.Equal(2, a11y.AccessModesSufficient.Count);
        Assert.Equal(["textual", "visual"], a11y.AccessModesSufficient[0]);
        Assert.Equal(["structuralNavigation", "alternativeText"], a11y.Features);
        Assert.Equal(["none"], a11y.Hazards);
        Assert.Equal("Fully accessible.", a11y.Summary);
        Assert.Equal("Test Certifier", a11y.CertifiedBy);
        Assert.Equal("Gold", a11y.Credential);
        Assert.Equal("https://example.com/report", a11y.Report);
        Assert.Contains("https://www.w3.org/TR/epub-a11y-11#wcag-2.1-aa", a11y.ConformsTo);
        Assert.Contains("http://www.idpf.org/epub/a11y/accessibility-20170105.html#wcag-aa", a11y.ConformsTo);
        Assert.Contains(new BookGroup("Classics", CollectionKinds.Collection, 7m), metadata.Collections);
    }

    [Fact]
    public async Task Epub_without_accessibility_metadata_has_none()
    {
        var path = EpubBuilder.Epub3().WriteTo(directory.Combine("plain.epub"));

        var metadata = (await new EpubBookReader().ReadAsync(path, Ct)).Metadata;

        Assert.Null(metadata.Accessibility);
        Assert.Null(metadata.ReadingProgression);
    }

    [Fact]
    public async Task Epub_descriptions_are_sanitised()
    {
        var builder = EpubBuilder.Epub3();
        builder.Description = HostileFormats.XssDescription;
        var path = builder.WriteTo(directory.Combine("xss.epub"));

        var description = (await new EpubBookReader().ReadAsync(path, Ct)).Metadata.Description;

        Assert.DoesNotContain("script", description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Safe text", description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("EPUB Accessibility 1.0 - WCAG 2.0 Level A", "http://www.idpf.org/epub/a11y/accessibility-20170105.html#wcag-a")]
    [InlineData("EPUB Accessibility 1.1 - WCAG 2.2 Level AAA", "https://www.w3.org/TR/epub-a11y-11#wcag-2.2-aaa")]
    [InlineData("https://example.com/profile", "https://example.com/profile")]
    [InlineData("Something else", null)]
    public void Conformance_text_maps_to_uris(string value, string? expected) =>
        Assert.Equal(expected, EpubAccessibilityMapper.ConformanceUri(value));

    [Fact]
    public void Registry_resolves_every_reader_by_extension()
    {
        var registry = new BookReaderRegistry(
        [
            new EpubBookReader(), new Pdf.PdfBookReader(), new Mobi.MobiBookReader(), new FictionBook.Fb2BookReader(),
            new Text.MarkdownBookReader(), new Text.PlainTextBookReader(), new Comics.ComicArchiveReader(), new Audio.AudioBookReader(),
        ]);

        foreach (var extension in new[] { ".epub", ".pdf", ".mobi", ".azw", ".azw3", ".fb2", ".md", ".markdown", ".txt", ".cbz", ".cbr", ".cb7", ".cbt", ".mp3", ".m4b", ".m4a", ".flac", ".ogg", ".opus", ".aac", ".wav" })
        {
            Assert.True(registry.IsSupported("book" + extension.ToUpperInvariant()), extension);
        }

        Assert.False(registry.IsSupported("book.docx"));
        Assert.Equal("application/octet-stream", new Comics.ComicArchiveReader().GetMediaType("x.zip"));
    }

    public void Dispose() => directory.Dispose();
}
