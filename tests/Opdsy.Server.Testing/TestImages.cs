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

    public static byte[] CalibrePlaceholder(int width = 590, int height = 750) => Draw(width, height, canvas =>
    {
        using var ink = new SKPaint { Color = SKColors.Black };
        canvas.DrawRect(width * 0.15f, height * 0.04f, width * 0.7f, height * 0.04f, ink);
        canvas.DrawRect(width * 0.3f, height * 0.1f, width * 0.4f, height * 0.03f, ink);
        canvas.DrawRect(width * 0.35f, height * 0.35f, width * 0.3f, height * 0.3f, ink);
        canvas.DrawRect(width * 0.35f, height * 0.95f, width * 0.3f, height * 0.02f, ink);
    });

    public static byte[] TextPage(int width = 576, int height = 816) => Draw(width, height, canvas =>
    {
        using var ink = new SKPaint { Color = SKColors.Black };
        for (var y = height * 0.08f; y < height * 0.9f; y += height / 32f)
        {
            canvas.DrawRect(width * 0.1f, y, width * 0.8f, height / 140f, ink);
        }
    });

    private static byte[] Draw(int width, int height, Action<SKCanvas> paint)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            paint(canvas);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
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
