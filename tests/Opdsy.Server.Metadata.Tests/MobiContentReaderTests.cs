using System.Text;
using Opdsy.Server.Metadata.Mobi;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class MobiContentReaderTests : IDisposable
{
    private const string Book =
        """
        <html><head><guide><reference type="toc" title="Contents" filepos=0000000XXX /></guide></head><body>
        <p width="2em" height="1em"><img recindex="00001" width="100%" height="100%" /></p><a/><mbp:pagebreak/>
        <div><a filepos=0000000YYY >Chapter One</a><br/><a filepos=0000000ZZZ >Chapter Two</a></div><mbp:pagebreak/>
        <h2>Chapter One</h2><p onclick="steal()">Once upon a time.</p><script>bad()</script><mbp:pagebreak/>
        <h2>Chapter Two</h2><p>The end.</p><mbp:pagebreak/>
        </body></html>
        """;

    private readonly TestDirectory directory = new("opdsy-mobi-content-");
    private readonly MobiContentReader reader = new();

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Mobi_text_is_split_into_linked_parts_with_images_and_a_contents(bool compress, bool trailing)
    {
        var path = new MobiBuilder { Text = Positioned(Book), Cover = TestImages.Jpeg(20, 30), Compress = compress, TrailingEntries = trailing }
            .WriteTo(directory.Combine("book.mobi"));

        var structure = reader.ReadStructure(path);

        Assert.Equal("A Mobi Book", structure.Title);
        Assert.Equal(["part0001.html", "part0002.html", "part0003.html", "part0004.html"], structure.Spine.Select(s => s.Href));
        Assert.All(structure.Spine, s => Assert.True(s.Size > 0));
        Assert.True(structure.Spine[2].Size > structure.Spine[3].Size);
        var text = Positioned(Book);
        var breaks = System.Text.RegularExpressions.Regex.Matches(text, "<mbp:pagebreak/>").Select(m => (long)m.Index).ToList();
        Assert.Equal(
            [breaks[0], breaks[1] - breaks[0], breaks[2] - breaks[1], Encoding.ASCII.GetByteCount(text) - breaks[2]],
            structure.Spine.Select(s => s.Size));
        Assert.Equal(["Chapter One", "Chapter Two"], structure.Toc.Select(t => t.Label));
        Assert.Equal("part0003.html", structure.Toc[0].Href.Split('#')[0]);
        Assert.Equal("part0004.html", structure.Toc[1].Href.Split('#')[0]);

        var cover = Html("part0001.html");
        Assert.Contains("<img src=\"image00001\">", cover, StringComparison.Ordinal);
        Assert.Contains("text-indent: 2em; margin-top: 1em", cover, StringComparison.Ordinal);
        Assert.Contains("<a></a>", cover, StringComparison.Ordinal);
        var contents = Html("part0002.html");
        Assert.Contains($"href=\"{structure.Toc[0].Href}\"", contents, StringComparison.Ordinal);
        var chapter = Html("part0003.html");
        Assert.Contains($"id=\"{structure.Toc[0].Href.Split('#')[1]}\"", chapter, StringComparison.Ordinal);
        Assert.DoesNotContain("script", chapter, StringComparison.Ordinal);
        Assert.DoesNotContain("onclick", chapter, StringComparison.Ordinal);
        Assert.DoesNotContain("mbp:", chapter, StringComparison.Ordinal);

        var image = reader.ReadResource(path, "image00001");
        Assert.Equal("image/jpeg", image!.MediaType);
        Assert.Null(reader.ReadResource(path, "image00002"));
        Assert.Null(reader.ReadResource(path, "part0009.html"));
        Assert.Null(reader.ReadResource(path, "../book.mobi"));

        string Html(string href)
        {
            var resource = reader.ReadResource(path, href)!;
            Assert.Equal("text/html; charset=utf-8", resource.MediaType);
            return Encoding.UTF8.GetString(resource.Content);
        }
    }

    [Fact]
    public void Headings_build_the_contents_when_the_book_has_no_guide()
    {
        var path = new MobiBuilder { Text = "<html><body><h1>Part</h1><h2>Start</h2><p>Text</p></body></html>" }.WriteTo(directory.Combine("plain.mobi"));

        var structure = reader.ReadStructure(path);

        Assert.Equal([("Part", 0), ("Start", 1)], structure.Toc.Select(t => (t.Label, t.Depth)));
        Assert.Equal("part0001.html#heading1", structure.Toc[0].Href);
    }

    [Theory]
    [InlineData(1, 6)]
    [InlineData(0, 8)]
    public void Protected_and_kf8_books_are_refused(ushort encryption, uint version)
    {
        var path = new MobiBuilder { Encryption = encryption, Version = version }.WriteTo(directory.Combine("locked.mobi"));

        Assert.Throws<InvalidBookException>(() => reader.ReadStructure(path));
    }

    public void Dispose() => directory.Dispose();

    private static string Positioned(string html)
    {
        var bytes = Encoding.UTF8.GetBytes(html);
        string Find(string marker) => Encoding.UTF8.GetString(bytes).IndexOf(marker, StringComparison.Ordinal).ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
        var toc = Find("<div>");
        var one = Find("<h2>Chapter One");
        var two = Find("<h2>Chapter Two");
        return html.Replace("XXX", toc, StringComparison.Ordinal).Replace("YYY", one, StringComparison.Ordinal).Replace("ZZZ", two, StringComparison.Ordinal);
    }
}
