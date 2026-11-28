using System.Text;
using Opdsy.Server.Metadata.Covers;

namespace Opdsy.Server.Metadata.Mobi;

public sealed class MobiBookReader(FormatLimits limits) : IBookReader
{
    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mobi"] = MediaTypes.Mobi,
        [".azw"] = MediaTypes.Kindle,
        [".azw3"] = MediaTypes.Kindle,
    };

    public MobiBookReader()
        : this(FormatLimits.Default)
    {
    }

    public IReadOnlyCollection<string> Extensions => Types.Keys;

    public string GetMediaType(string path) => BookFiles.MediaTypeFor(path, Types);

    public Task<BookReadResult> ReadAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => Read(path, true), cancellationToken);

    public async Task<byte[]?> ReadCoverAsync(string path, CancellationToken cancellationToken) =>
        (await Task.Run(() => Read(path, true), cancellationToken)).Cover;

    private BookReadResult Read(string path, bool withCover)
    {
        try
        {
            using var stream = BookFiles.OpenSync(path);
            var file = MobiFile.Open(stream, limits);
            var metadata = MobiMetadataMapper.Map(file) with { WordCount = CountWords(file) };
            var cover = withCover ? file.ReadCover() : null;
            return new BookReadResult(metadata, PlaceholderCoverDetector.IsPlaceholder(cover) ? null : cover);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or OverflowException or DecoderFallbackException)
        {
            throw new InvalidBookException("The MOBI file could not be read.", ex);
        }
    }

    private int? CountWords(MobiFile file)
    {
        try
        {
            var words = WordCounter.CountHtml(file.TextEncoding.GetString(MobiText.Read(file, limits.MaxPageBytes)));
            return words > 0 ? words : null;
        }
        catch (Exception ex) when (ex is InvalidBookException or IOException or ArgumentException or OverflowException or DecoderFallbackException or IndexOutOfRangeException)
        {
            return null;
        }
    }
}
