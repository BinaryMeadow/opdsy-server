using Opdsy.Server.Metadata.Covers;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class CoverImageProcessorTests
{
    [Fact]
    public void Thumbnails_keep_aspect_ratio_and_full_size_passes_through()
    {
        var source = TestImages.Png(1000, 1500);

        var processed = CoverImageProcessor.Process(source, [256, 512]);

        Assert.NotNull(processed);
        Assert.Same(source, processed.Full.Data);
        Assert.Equal((1000, 1500), (processed.Full.Width, processed.Full.Height));
        Assert.Equal((256, 384), (processed.Thumbnails[0].Width, processed.Thumbnails[0].Height));
        Assert.Equal((512, 768), (processed.Thumbnails[1].Width, processed.Thumbnails[1].Height));
        Assert.Equal((256, 384), TestImages.Measure(processed.Thumbnails[0].Data));
        Assert.Equal("image/jpeg", processed.Thumbnails[0].MediaType);
    }

    [Fact]
    public void Small_images_are_never_upscaled_and_transparency_uses_png()
    {
        var processed = CoverImageProcessor.Process(TestImages.Png(100, 50, opaque: false), [256]);

        Assert.NotNull(processed);
        Assert.Equal((100, 50), (processed.Thumbnails[0].Width, processed.Thumbnails[0].Height));
        Assert.Equal("image/png", processed.Thumbnails[0].MediaType);
    }

    [Fact]
    public void Jpeg_source_passes_through()
    {
        var processed = CoverImageProcessor.Process(TestImages.Jpeg(600, 900), [256]);

        Assert.Equal("image/jpeg", processed?.Full.MediaType);
    }

    [Fact]
    public void Undecodable_bytes_give_no_cover() =>
        Assert.Null(CoverImageProcessor.Process([1, 2, 3, 4], [256]));

    [Theory]
    [InlineData(1000, 1500, 256, 256, 384)]
    [InlineData(333, 500, 256, 256, 384)]
    [InlineData(100, 3, 256, 100, 3)]
    [InlineData(5000, 1, 256, 256, 1)]
    public void Scaled_size_is_rounded_and_clamped(int width, int height, int target, int expectedWidth, int expectedHeight) =>
        Assert.Equal((expectedWidth, expectedHeight), CoverImageProcessor.ScaledSize(width, height, target));
}
