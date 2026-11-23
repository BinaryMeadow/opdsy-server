using PDFtoImage;
using SkiaSharp;
using UglyToad.PdfPig;

namespace Opdsy.Server.Metadata.Pdf;

public sealed class PdfBookReader(FormatLimits limits) : IBookReader
{
    public const int CoverWidth = 1200;
    public const float MaxAspectRatio = 4f;
    public const int CoverQuality = 90;

    public PdfBookReader()
        : this(FormatLimits.Default)
    {
    }

    public IReadOnlyCollection<string> Extensions { get; } = [".pdf"];

    public string GetMediaType(string path) => MediaTypes.Pdf;

    public Task<BookReadResult> ReadAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => new BookReadResult(ReadMetadata(path), RenderCover(path, cancellationToken)), cancellationToken);

    public Task<byte[]?> ReadCoverAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => RenderCover(path, cancellationToken), cancellationToken);

    private BookMetadata ReadMetadata(string path)
    {
        try
        {
            using var stream = BookFiles.OpenSync(path);
            using var document = PdfDocument.Open(stream, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
            var info = document.Information;
            var xmp = document.TryGetXmpMetadata(out var metadata) ? PdfXmpMapper.Read(metadata.GetXmlBytes(), limits.MaxMetadataBytes) : new BookMetadata();
            var fromInfo = new BookMetadata
            {
                Title = BookFiles.Trim(info.Title),
                Contributors = [.. BookFiles.SplitList(info.Author, ';', '&').Select(a => new BookContributor(a, ContributorRoles.Author))],
                Description = DescriptionSanitiser.FromPlainText(info.Subject),
                Subjects = [.. BookFiles.SplitList(info.Keywords, ',', ';').Select(k => new BookSubject(k))],
                Published = info.GetCreatedDateTimeOffset() is { } created ? DateOnly.FromDateTime(created.UtcDateTime) : null,
            };
            return Merge(xmp, fromInfo) with { NumberOfPages = document.NumberOfPages > 0 ? document.NumberOfPages : null };
        }
        catch (Exception ex) when (ArchiveFailures.IsReadFailure(ex))
        {
            throw new InvalidBookException("The PDF could not be read.", ex);
        }
    }

    private static BookMetadata Merge(BookMetadata xmp, BookMetadata info) => xmp with
    {
        Title = xmp.Title ?? info.Title,
        Contributors = xmp.Contributors.Count > 0 ? xmp.Contributors : info.Contributors,
        Description = xmp.Description ?? info.Description,
        Subjects = xmp.Subjects.Count > 0 ? xmp.Subjects : info.Subjects,
        Published = xmp.Published ?? info.Published,
    };

    private byte[]? RenderCover(string path, CancellationToken cancellationToken)
    {
        if (!(OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()) || new FileInfo(path).Length > limits.MaxPdfRenderBytes)
        {
            return null;
        }

        try
        {
            lock (PdfiumGate.Lock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var stream = BookFiles.OpenSync(path);
                var size = Conversion.GetPageSize(stream, 0, leaveOpen: true, password: null);
                stream.Position = 0;
                var tall = size.Width <= 0 || size.Height / size.Width > MaxAspectRatio;
                var options = tall
                    ? new RenderOptions(Height: CoverWidth, WithAspectRatio: true, WithAnnotations: true)
                    : new RenderOptions(Width: CoverWidth, WithAspectRatio: true, WithAnnotations: true);
                using var bitmap = Conversion.ToImage(stream, 0, leaveOpen: false, password: null, options);
                using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, CoverQuality);
                return data?.ToArray();
            }
        }
        catch (Exception ex) when (ArchiveFailures.IsReadFailure(ex))
        {
            return null;
        }
    }
}
