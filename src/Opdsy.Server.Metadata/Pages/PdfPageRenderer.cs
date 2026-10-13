using Opdsy.Server.Metadata.Covers;
using Opdsy.Server.Metadata.Pdf;
using PDFtoImage;
using SkiaSharp;

namespace Opdsy.Server.Metadata.Pages;

public sealed record PdfRenderSettings(int Dpi, int MaxWidth)
{
    public const float MaxAspectRatio = 4f;

    public static PdfRenderSettings Default { get; } = new(150, 2048);

    public (int Width, int Height) PixelSize(float widthPoints, float heightPoints)
    {
        var width = Math.Max(1d, widthPoints * Dpi / 72d);
        var height = Math.Max(1d, heightPoints * Dpi / 72d);
        var scale = Math.Min(1d, MaxWidth / width);
        scale = Math.Min(scale, MaxWidth * MaxAspectRatio / height);
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }
}

public sealed class PdfPageRenderer(FormatLimits limits)
{
    public PdfPageRenderer()
        : this(FormatLimits.Default)
    {
    }

    public static bool IsSupported => PdfiumGate.IsSupported;

    public IReadOnlyList<PageInfo> List(string path, PdfRenderSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        EnsureRenderable(path);
        if (!PdfiumGate.IsSupported)
        {
            throw new InvalidBookException("PDF rendering is not supported on this platform.");
        }

        try
        {
            lock (PdfiumGate.Lock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var stream = BookFiles.OpenSync(path);
                var sizes = Conversion.GetPageSizes(stream, leaveOpen: false, password: null);
                return [.. sizes.Select((size, index) =>
                {
                    var (width, height) = settings.PixelSize(size.Width, size.Height);
                    return new PageInfo(index, Name(index), "image/jpeg", width, height, 0);
                })];
            }
        }
        catch (Exception ex) when (ArchiveFailures.IsReadFailure(ex))
        {
            throw new InvalidBookException("The PDF could not be read.", ex);
        }
    }

    public EncodedImage Render(string path, int index, int width, int height, CancellationToken cancellationToken)
    {
        EnsureRenderable(path);
        if (!PdfiumGate.IsSupported)
        {
            throw new InvalidBookException("PDF rendering is not supported on this platform.");
        }

        try
        {
            lock (PdfiumGate.Lock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var stream = BookFiles.OpenSync(path);
                var options = new RenderOptions(Width: width, Height: height, WithAspectRatio: false, WithAnnotations: true, BackgroundColor: SKColors.White);
                using var bitmap = Conversion.ToImage(stream, index, leaveOpen: false, password: null, options);
                using var image = SKImage.FromBitmap(bitmap);
                using var data = image.Encode(SKEncodedImageFormat.Jpeg, CoverImageProcessor.JpegQuality)
                    ?? throw new InvalidBookException("The PDF page could not be encoded.");
                return new EncodedImage(data.ToArray(), "image/jpeg", bitmap.Width, bitmap.Height);
            }
        }
        catch (Exception ex) when (ArchiveFailures.IsReadFailure(ex))
        {
            throw new InvalidBookException("The PDF page could not be rendered.", ex);
        }
    }

    private static string Name(int index) => "page-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void EnsureRenderable(string path)
    {
        if (new FileInfo(path).Length > limits.MaxPdfRenderBytes)
        {
            throw new InvalidBookException("The PDF exceeds the render size limit.");
        }
    }
}
