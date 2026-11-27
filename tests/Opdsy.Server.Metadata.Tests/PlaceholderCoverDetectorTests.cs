using Opdsy.Server.Metadata.Covers;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class PlaceholderCoverDetectorTests
{
    [Fact]
    public void Calibre_generated_covers_are_detected()
    {
        Assert.Equal(PlaceholderKind.CalibreGenerated, PlaceholderCoverDetector.Classify(TestImages.CalibrePlaceholder()));
    }

    [Fact]
    public void Rasterised_text_pages_are_detected()
    {
        Assert.Equal(PlaceholderKind.TextPage, PlaceholderCoverDetector.Classify(TestImages.TextPage()));
    }

    [Fact]
    public void The_calibre_layout_at_another_size_is_not_a_placeholder()
    {
        Assert.False(PlaceholderCoverDetector.IsPlaceholder(TestImages.CalibrePlaceholder(600, 800)));
    }

    [Theory]
    [InlineData(590, 750)]
    [InlineData(600, 900)]
    public void Ordinary_covers_are_kept(int width, int height)
    {
        Assert.False(PlaceholderCoverDetector.IsPlaceholder(TestImages.Png(width, height)));
        Assert.False(PlaceholderCoverDetector.IsPlaceholder(TestImages.Jpeg(width, height)));
    }

    [Fact]
    public void Missing_or_invalid_data_is_not_a_placeholder()
    {
        Assert.False(PlaceholderCoverDetector.IsPlaceholder(null));
        Assert.False(PlaceholderCoverDetector.IsPlaceholder([]));
        Assert.False(PlaceholderCoverDetector.IsPlaceholder([1, 2, 3]));
    }
}
