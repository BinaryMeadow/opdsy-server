using SkiaSharp;

namespace Opdsy.Server.Testing;

public static class TestImages
{
    public static byte[] Png(int width, int height, bool opaque = true) => Encode(width, height, opaque, SKEncodedImageFormat.Png);

    public static byte[] Jpeg(int width, int height) => Encode(width, height, true, SKEncodedImageFormat.Jpeg);

    public static byte[] Webp(int width, int height) => Encode(width, height, true, SKEncodedImageFormat.Webp);

    public static (int Width, int Height) Measure(byte[] data)
    {
        using var copy = SKData.CreateCopy(data);
        using var codec = SKCodec.Create(copy) ?? throw new InvalidOperationException("Not an image.");
        return (codec.Info.Width, codec.Info.Height);
    }

    private static byte[] Encode(int width, int height, bool opaque, SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, opaque ? SKAlphaType.Opaque : SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(opaque ? new SKColor(200, 120, 40) : new SKColor(200, 120, 40, 128));
            using var paint = new SKPaint { Color = SKColors.Navy };
            canvas.DrawRect(0, 0, width / 2f, height / 2f, paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 90);
        return data.ToArray();
    }
}
