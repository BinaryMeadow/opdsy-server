using SkiaSharp;

namespace Opdsy.Server.Metadata.Covers;

public enum PlaceholderKind
{
    None,
    CalibreGenerated,
    TextPage,
}

public static class PlaceholderCoverDetector
{
    public const int CalibreWidth = 590;
    public const int CalibreHeight = 750;
    private const int SampleWidth = 300;
    private const int LightLuma = 225;
    private const int DarkLuma = 128;
    private const int GreyChroma = 40;

    public static bool IsPlaceholder(byte[]? image) => Classify(image) != PlaceholderKind.None;

    public static PlaceholderKind Classify(byte[]? image)
    {
        if (image is not { Length: > 0 })
        {
            return PlaceholderKind.None;
        }

        using var data = SKData.CreateCopy(image);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0 || (long)codec.Info.Width * codec.Info.Height > CoverImageProcessor.MaxPixels)
        {
            return PlaceholderKind.None;
        }

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
        {
            return PlaceholderKind.None;
        }

        var sample = Sample.From(decoded);
        if (codec.Info.Width == CalibreWidth && codec.Info.Height == CalibreHeight && IsCalibreGenerated(sample))
        {
            return PlaceholderKind.CalibreGenerated;
        }

        return IsTextPage(sample) ? PlaceholderKind.TextPage : PlaceholderKind.None;
    }

    private static bool IsCalibreGenerated(Sample sample)
    {
        var margin = Math.Max(2, sample.Width / 40);
        var titleRows = sample.Height / 6;
        var footerStart = sample.Height * 11 / 12;
        var border = 0;
        var light = 0;
        for (var y = 0; y < sample.Height; y++)
        {
            if (y >= titleRows && y < footerStart)
            {
                continue;
            }

            for (var x = 0; x < sample.Width; x++)
            {
                if (x >= margin && x < sample.Width - margin && y >= margin && y < sample.Height - margin)
                {
                    continue;
                }

                border++;
                light += sample.IsLight(x, y) ? 1 : 0;
            }
        }

        return light >= border * 0.97
            && sample.DarkFraction(0, titleRows) > 0.01
            && sample.DarkFraction(footerStart, sample.Height) is > 0.002 and < 0.12;
    }

    private static bool IsTextPage(Sample sample)
    {
        if (sample.GreyFraction() < 0.98 || sample.LightFraction() < 0.7)
        {
            return false;
        }

        var lines = 0;
        var inLine = false;
        var first = -1;
        var last = -1;
        for (var y = 0; y < sample.Height; y++)
        {
            var inked = sample.DarkFraction(y, y + 1) > 0.02;
            if (inked && !inLine)
            {
                lines++;
                first = first < 0 ? y : first;
            }

            if (inked)
            {
                last = y;
            }

            inLine = inked;
        }

        return lines >= 18 && last - first >= sample.Height / 2;
    }

    private sealed class Sample
    {
        private readonly byte[] luma;
        private readonly bool[] grey;

        private Sample(int width, int height)
        {
            Width = width;
            Height = height;
            luma = new byte[width * height];
            grey = new bool[width * height];
        }

        public int Width { get; }

        public int Height { get; }

        public static Sample From(SKBitmap bitmap)
        {
            var width = Math.Min(SampleWidth, bitmap.Width);
            var height = Math.Max(1, (int)Math.Round(bitmap.Height * (double)width / bitmap.Width));
            using var scaled = width == bitmap.Width
                ? bitmap.Copy(SKColorType.Rgba8888)
                : bitmap.Resize(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            var sample = new Sample(width, height);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var c = scaled.GetPixel(x, y);
                    var i = (y * width) + x;
                    sample.luma[i] = (byte)(((c.Red * 299) + (c.Green * 587) + (c.Blue * 114)) / 1000);
                    sample.grey[i] = Math.Max(c.Red, Math.Max(c.Green, c.Blue)) - Math.Min(c.Red, Math.Min(c.Green, c.Blue)) < GreyChroma;
                }
            }

            return sample;
        }

        public bool IsLight(int x, int y) => luma[(y * Width) + x] >= LightLuma;

        public double LightFraction() => luma.Count(l => l >= LightLuma) / (double)luma.Length;

        public double GreyFraction() => grey.Count(g => g) / (double)grey.Length;

        public double DarkFraction(int fromRow, int toRow)
        {
            var dark = 0;
            for (var i = fromRow * Width; i < toRow * Width; i++)
            {
                dark += luma[i] < DarkLuma ? 1 : 0;
            }

            return dark / (double)Math.Max(1, (toRow - fromRow) * Width);
        }
    }
}
