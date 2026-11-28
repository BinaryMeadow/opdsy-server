using SkiaSharp;

namespace Opdsy.Server.Metadata.Covers;

public sealed record EncodedImage(byte[] Data, string MediaType, int Width, int Height);

public sealed record ProcessedCover(EncodedImage Full, IReadOnlyList<EncodedImage> Thumbnails);

public static class CoverImageProcessor
{
    public const long MaxPixels = 100_000_000;
    public const int JpegQuality = 85;

    private static readonly Dictionary<SKEncodedImageFormat, string> PassThroughFormats = new()
    {
        [SKEncodedImageFormat.Jpeg] = "image/jpeg",
        [SKEncodedImageFormat.Png] = "image/png",
        [SKEncodedImageFormat.Gif] = "image/gif",
        [SKEncodedImageFormat.Webp] = "image/webp",
    };

    public static ProcessedCover? Process(byte[] source, IReadOnlyList<int> thumbnailWidths)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(thumbnailWidths);
        using var data = SKData.CreateCopy(source);
        using var codec = SKCodec.Create(data);
        if (codec is null || (long)codec.Info.Width * codec.Info.Height > MaxPixels || codec.Info.Width <= 0 || codec.Info.Height <= 0)
        {
            return null;
        }

        using var bitmap = SKBitmap.Decode(codec);
        if (bitmap is null)
        {
            return null;
        }

        var full = PassThroughFormats.TryGetValue(codec.EncodedFormat, out var mediaType)
            ? new EncodedImage(source, mediaType, bitmap.Width, bitmap.Height)
            : Encode(bitmap);
        return new ProcessedCover(full, [.. thumbnailWidths.Select(w => Resize(bitmap, w))]);
    }

    public static bool LooksLikeCover(byte[] source, int minWidth = 200, int minHeight = 250)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var data = SKData.CreateCopy(source);
        using var codec = SKCodec.Create(data);
        return codec is not null && codec.Info.Width >= minWidth && codec.Info.Height >= minHeight && codec.Info.Height >= codec.Info.Width;
    }

    public static (int Width, int Height) ScaledSize(int width, int height, int targetWidth)
    {
        var scaledWidth = Math.Clamp(targetWidth, 1, width);
        var scaledHeight = Math.Max(1, (int)Math.Round(height * (double)scaledWidth / width, MidpointRounding.AwayFromZero));
        return (scaledWidth, scaledHeight);
    }

    private static EncodedImage Resize(SKBitmap bitmap, int targetWidth)
    {
        var (width, height) = ScaledSize(bitmap.Width, bitmap.Height, targetWidth);
        if (width == bitmap.Width)
        {
            return Encode(bitmap);
        }

        using var resized = bitmap.Resize(new SKImageInfo(width, height, bitmap.ColorType, bitmap.AlphaType), new SKSamplingOptions(SKCubicResampler.Mitchell))
            ?? throw new InvalidOperationException("The cover could not be resized.");
        return Encode(resized);
    }

    internal static EncodedImage Encode(SKBitmap bitmap)
    {
        var opaque = IsOpaque(bitmap);
        var format = opaque ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png;
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(format, JpegQuality) ?? throw new InvalidOperationException("The cover could not be encoded.");
        return new EncodedImage(encoded.ToArray(), opaque ? "image/jpeg" : "image/png", bitmap.Width, bitmap.Height);
    }

    internal static bool IsOpaque(SKBitmap bitmap)
    {
        if (bitmap.AlphaType == SKAlphaType.Opaque || bitmap.ColorType == SKColorType.Gray8)
        {
            return true;
        }

        if (bitmap.ColorType is not (SKColorType.Rgba8888 or SKColorType.Bgra8888))
        {
            return false;
        }

        var pixels = bitmap.GetPixelSpan();
        var rowBytes = bitmap.RowBytes;
        var width = bitmap.Width * 4;
        for (var y = 0; y < bitmap.Height; y++)
        {
            var row = pixels.Slice(y * rowBytes, width);
            for (var x = 3; x < width; x += 4)
            {
                if (row[x] != 255)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
