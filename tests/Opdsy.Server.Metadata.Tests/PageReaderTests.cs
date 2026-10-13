using System.Buffers.Binary;
using Opdsy.Server.Metadata.Pages;
using Opdsy.Server.Testing;
using SkiaSharp;

namespace Opdsy.Server.Metadata.Tests;

public sealed class PageReaderTests : IDisposable
{
    private readonly TestDirectory directory = new("opdsy-pages-");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<ComicFormat, bool> Formats => new()
    {
        { ComicFormat.Zip, false },
        { ComicFormat.Rar, false },
        { ComicFormat.SevenZip, false },
        { ComicFormat.Tar, false },
    };

    [Fact]
    public void Png_and_jpeg_headers_give_dimensions_without_decoding()
    {
        Assert.Equal(new ImageDimensions("image/png", 41, 63), ImageHeader.Read(TestImages.Png(41, 63)));
        Assert.Equal(new ImageDimensions("image/jpeg", 70, 30), ImageHeader.Read(TestImages.Jpeg(70, 30)));
    }

    [Fact]
    public void Webp_variants_are_measured()
    {
        Assert.Equal(new ImageDimensions("image/webp", 33, 21), ImageHeader.Read(Webp(33, 21, 80)));
        Assert.Equal(new ImageDimensions("image/webp", 33, 21), ImageHeader.Read(Webp(33, 21, 100)));
        var extended = new byte[30];
        "RIFF"u8.CopyTo(extended);
        "WEBPVP8X"u8.CopyTo(extended.AsSpan(8));
        extended[24] = 99;
        extended[27] = 49;
        Assert.Equal(new ImageDimensions("image/webp", 100, 50), ImageHeader.Read(extended));
    }

    [Fact]
    public void Gif_and_bmp_headers_are_measured()
    {
        var gif = new byte[13];
        "GIF89a"u8.CopyTo(gif);
        BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(6), 12);
        BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(8), 34);
        var bmp = new byte[54];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), 7);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), -9);

        Assert.Equal(new ImageDimensions("image/gif", 12, 34), ImageHeader.Read(gif));
        Assert.Equal(new ImageDimensions("image/bmp", 7, 9), ImageHeader.Read(bmp));
    }

    [Fact]
    public void Garbage_and_truncated_headers_are_rejected()
    {
        var jpeg = TestImages.Jpeg(20, 20);
        Assert.Null(ImageHeader.Read([1, 2, 3]));
        Assert.Null(ImageHeader.Read(new byte[64]));
        Assert.Null(ImageHeader.Read(jpeg.AsSpan(0, 6)));
        Assert.Null(ImageHeader.Read([0xFF, 0xD8, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Null(ImageHeader.Read([0xFF, 0xD8, 0xFF, 0xFF, 0xD9, 0x00, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Equal("image/jpeg", ImageHeader.MediaTypeForName("a/b/PAGE.JPG"));
        Assert.Equal("application/octet-stream", ImageHeader.MediaTypeForName("readme"));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Pages_are_listed_in_natural_order_with_dimensions(ComicFormat format, bool solid)
    {
        var path = ComicBuilder.WithPages(format, "p10.png", "p2.png", "p1.png", "notes.txt").WriteTo(directory.Combine("comic." + format));
        var captured = new List<int>();

        var listing = new ComicPageReader().List(path, (page, _) => captured.Add(page.Index), Ct);

        Assert.Equal(solid, listing.IsSolid);
        Assert.Equal(["p1.png", "p2.png", "p10.png"], listing.Pages.Select(p => p.EntryName));
        Assert.Equal([42, 41, 40], listing.Pages.Select(p => p.Width!.Value));
        Assert.Equal([62, 61, 60], listing.Pages.Select(p => p.Height!.Value));
        Assert.All(listing.Pages, p => Assert.Equal("image/png", p.MediaType));
        Assert.Equal(solid ? 3 : 0, captured.Count);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void A_single_page_is_read_by_entry(ComicFormat format, bool solid)
    {
        _ = solid;
        var builder = ComicBuilder.WithPages(format, "a.png", "b.png");
        var path = builder.WriteTo(directory.Combine("comic." + format));

        var data = new ComicPageReader().ReadPage(path, "b.png", Ct);

        Assert.Equal(builder.Entries[1].Data, data);
        Assert.Throws<InvalidBookException>(() => new ComicPageReader().ReadPage(path, "missing.png", Ct));
    }

    [Fact]
    public void Solid_rar_archives_are_extracted_sequentially()
    {
        var builder = ComicBuilder.WithPages(ComicFormat.Rar, "2.png", "1.png");
        builder.Solid = true;
        var path = builder.WriteTo(directory.Combine("solid.cbr"));
        var captured = new Dictionary<int, byte[]>();

        var listing = new ComicPageReader().List(path, (page, data) => captured[page.Index] = data, Ct);

        Assert.True(listing.IsSolid);
        Assert.Equal(builder.Entries[1].Data, captured[0]);
        Assert.Equal(builder.Entries[0].Data, captured[1]);
        Assert.Equal(41, listing.Pages[0].Width);
    }

    [Fact]
    public void Limits_reject_hostile_archives()
    {
        var path = ComicBuilder.WithPages(ComicFormat.Zip, "1.png", "2.png", "3.png").WriteTo(directory.Combine("many.cbz"));
        var garbage = directory.Combine("garbage.cbz");
        File.WriteAllBytes(garbage, [1, 2, 3, 4, 5, 6, 7, 8]);

        Assert.Throws<InvalidBookException>(() => new ComicPageReader(FormatLimits.Default with { MaxArchiveEntries = 2 }).List(path, null, Ct));
        Assert.Throws<InvalidBookException>(() => new ComicPageReader(FormatLimits.Default with { MaxArchiveUncompressedBytes = 10 }).List(path, null, Ct));
        Assert.Throws<InvalidBookException>(() => new ComicPageReader().List(garbage, null, Ct));
        Assert.Throws<InvalidBookException>(() => new ComicPageReader().ReadPage(garbage, "1.png", Ct));
    }

    [Fact]
    public void Unknown_images_fall_back_to_the_extension()
    {
        var builder = new ComicBuilder();
        builder.Entries.Add(("page.jpg", [1, 2, 3]));
        var path = builder.WriteTo(directory.Combine("odd.cbz"));

        var page = Assert.Single(new ComicPageReader().List(path, null, Ct).Pages);

        Assert.Equal("image/jpeg", page.MediaType);
        Assert.Null(page.Width);
    }

    [Fact]
    public void Pdf_pages_are_sized_and_rendered_within_limits()
    {
        Assert.SkipUnless(PdfPageRenderer.IsSupported, "PDF rendering is not supported here.");
        var path = new PdfBuilder { Pages = 2, Width = 300, Height = 400 }.WriteTo(directory.Combine("doc.pdf"));
        var renderer = new PdfPageRenderer();

        var pages = renderer.List(path, new PdfRenderSettings(72, 2048), Ct);
        var image = renderer.Render(path, 1, pages[1].Width!.Value, pages[1].Height!.Value, Ct);

        Assert.Equal(2, pages.Count);
        Assert.Equal((300, 400), (pages[0].Width!.Value, pages[0].Height!.Value));
        Assert.Equal("image/jpeg", image.MediaType);
        Assert.Equal((300, 400), TestImages.Measure(image.Data));
        Assert.Throws<InvalidBookException>(() => new PdfPageRenderer(FormatLimits.Default with { MaxPdfRenderBytes = 10 }).List(path, PdfRenderSettings.Default, Ct));
    }

    [Fact]
    public void Pdf_pixel_sizes_are_capped()
    {
        var settings = new PdfRenderSettings(144, 1000);

        Assert.Equal((600, 800), settings.PixelSize(300, 400));
        Assert.Equal((1000, 1333), settings.PixelSize(3000, 4000));
        var (width, height) = settings.PixelSize(100, 10000);
        Assert.True(height <= 4000);
        Assert.True(width >= 1);
    }

    [Fact]
    public void Unreadable_pdfs_are_rejected()
    {
        Assert.SkipUnless(PdfPageRenderer.IsSupported, "PDF rendering is not supported here.");
        var path = directory.Combine("broken.pdf");
        File.WriteAllBytes(path, [1, 2, 3, 4]);

        Assert.Throws<InvalidBookException>(() => new PdfPageRenderer().List(path, PdfRenderSettings.Default, Ct));
        Assert.Throws<InvalidBookException>(() => new PdfPageRenderer().Render(path, 0, 100, 100, Ct));
    }

    [Fact]
    public void Resizing_preserves_the_aspect_ratio_and_skips_small_images()
    {
        var resized = PageImageProcessor.Resize(TestImages.Png(800, 1200), 320)!;

        Assert.Equal((320, 480), (resized.Width, resized.Height));
        Assert.Equal((320, 480), TestImages.Measure(resized.Data));
        Assert.Null(PageImageProcessor.Resize(TestImages.Png(100, 100), 320));
        Assert.Null(PageImageProcessor.Resize([1, 2, 3], 320));
        Assert.Equal(200, PageImageProcessor.Resize(TestImages.Jpeg(1000, 500), 200)!.Width);
    }

    [Fact]
    public void Images_can_be_converted_to_a_compatible_format()
    {
        var converted = PageImageProcessor.ToCompatible(Webp(30, 20, 80))!;

        Assert.True(PageImageProcessor.IsCompatible(converted.MediaType));
        Assert.False(PageImageProcessor.IsCompatible("image/webp"));
        Assert.Null(PageImageProcessor.ToCompatible([9, 9, 9]));
    }

    public void Dispose() => directory.Dispose();

    private static byte[] Webp(int width, int height, int quality)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Teal);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Webp, quality);
        return data.ToArray();
    }
}
