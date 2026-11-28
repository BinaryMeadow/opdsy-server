using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Metadata;

namespace Opdsy.Server.Library.Scanning;

public sealed record ExtractedBook(string MediaType, BookMetadata Metadata, byte[]? Cover, string? Error = null)
{
    public bool Failed => Error is not null;
}

public sealed partial class BookExtractor(BookReaderRegistry readers, IOptions<LibraryOptions> options, ILogger<BookExtractor> logger)
{
    public const int CurrentExtractionVersion = 15;
    public const int EbookExtractionVersion = 15;
    public const int PartExtractionVersion = 12;
    public const int BaseExtractionVersion = 11;
    public const int MaxErrorLength = 500;

    private static readonly HashSet<string> EbookExtensions = new(StringComparer.OrdinalIgnoreCase) { ".epub", ".mobi", ".azw", ".azw3" };

    public bool IsSupported(string relativePath) => readers.IsSupported(relativePath);

    public static bool IsCurrent(string relativePath, int version) =>
        version >= (EbookExtensions.Contains(Path.GetExtension(relativePath)) ? EbookExtractionVersion
            : AudiobookGrouper.IsPart(relativePath) ? PartExtractionVersion : BaseExtractionVersion);

    public async Task<ExtractedBook?> ExtractAsync(string fullPath, string relativePath, CancellationToken cancellationToken)
    {
        if (!readers.TryGet(relativePath, out var reader))
        {
            return null;
        }

        var mediaType = reader.GetMediaType(relativePath);
        var fallback = FilenameMetadataParser.Parse(relativePath);
        var reason = "";
        try
        {
            var result = await reader.ReadAsync(fullPath, cancellationToken).WaitAsync(options.Value.Formats.ExtractionTimeout, cancellationToken);
            return new ExtractedBook(mediaType, (result.Metadata with { Contributors = ContributorNames.Clean(result.Metadata.Contributors, result.Metadata.Title) }).WithFallback(fallback), result.Cover);
        }
        catch (InvalidBookException ex)
        {
            reason = ex.Message;
        }
        catch (TimeoutException)
        {
            reason = $"Reading the file took longer than {options.Value.Formats.ExtractionTimeout}.";
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            reason = $"Unexpected {ex.GetType().Name}: {ex.Message}";
        }

        reason = reason.Length > MaxErrorLength ? reason[..MaxErrorLength] : reason;
        LogInvalidBook(relativePath, reason);
        return new ExtractedBook(mediaType, fallback, null, reason);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Book {RelativePath} could not be read, using filename metadata: {Reason}")]
    private partial void LogInvalidBook(string relativePath, string reason);
}
