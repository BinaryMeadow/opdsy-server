using Opdsy.Server.Metadata.Covers;
using SkiaSharp;

namespace Opdsy.Server.Metadata.Pages;

public static class PageImageProcessor
{
    public const long MaxPixels = 100_000_000;

    private static readonly HashSet<string> CompatibleTypes = new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/gif" };

    private static readonly HashSet<string> DecodableTypes = new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/gif", "image/webp", "image/bmp" };

    public static bool IsCompatible(string mediaType) => CompatibleTypes.Contains(mediaType);

    public static bool CanDecode(string mediaType) => DecodableTypes.Contains(mediaType);

    public static EncodedImage? Resize(byte[] source, int targetWidth)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(targetWidth, 1);
        using var data = SKData.CreateCopy(source);
        using var codec = SKCodec.Create(data);
        if (!IsDecodable(codec) || codec!.Info.Width <= targetWidth)
        {
            return null;
        }

        var (width, height) = CoverImageProcessor.ScaledSize(codec.Info.Width, codec.Info.Height, targetWidth);
        using var decoded = Decode(codec, width, height);
        if (decoded is null)
        {
            return null;
        }

        using var resized = decoded.Width == width && decoded.Height == height
            ? decoded.Copy()
            : decoded.Resize(new SKImageInfo(width, height, decoded.ColorType, decoded.AlphaType), new SKSamplingOptions(SKCubicResampler.Mitchell));
        return resized is null ? null : CoverImageProcessor.Encode(resized);
    }

    public static EncodedImage? ToCompatible(byte[] source)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var data = SKData.CreateCopy(source);
        using var codec = SKCodec.Create(data);
        if (!IsDecodable(codec))
        {
            return null;
        }

        using var bitmap = SKBitmap.Decode(codec);
        return bitmap is null ? null : CoverImageProcessor.Encode(bitmap);
    }

    private static bool IsDecodable(SKCodec? codec) =>
        codec is not null && codec.Info.Width > 0 && codec.Info.Height > 0 && (long)codec.Info.Width * codec.Info.Height <= MaxPixels;

    private static SKBitmap? Decode(SKCodec codec, int width, int height)
    {
        var scaled = codec.GetScaledDimensions((float)width / codec.Info.Width);
        var size = scaled.Width >= width && scaled.Height >= height ? scaled : new SKSizeI(codec.Info.Width, codec.Info.Height);
        var info = new SKImageInfo(size.Width, size.Height, SKImageInfo.PlatformColorType, codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
        SKBitmap? bitmap = new SKBitmap(info);
        try
        {
            var result = codec.GetPixels(info, bitmap.GetPixels());
            if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
            {
                return null;
            }

            var decoded = bitmap;
            bitmap = null;
            return decoded;
        }
        finally
        {
            bitmap?.Dispose();
        }
    }
}
