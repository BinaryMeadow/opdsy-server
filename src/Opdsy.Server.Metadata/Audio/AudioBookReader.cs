using ATL;

namespace Opdsy.Server.Metadata.Audio;

public sealed class AudioBookReader(FormatLimits limits) : IBookReader
{
    public const string StandaloneExtension = ".m4b";

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".m4b"] = "audio/mp4",
        [".m4a"] = "audio/mp4",
        [".mp3"] = "audio/mpeg",
        [".ogg"] = "audio/ogg",
        [".opus"] = "audio/ogg",
        [".flac"] = "audio/flac",
        [".aac"] = "audio/aac",
        [".wav"] = "audio/wav",
    };

    static AudioBookReader()
    {
        Settings.OutputStacktracesToConsole = false;
    }

    public AudioBookReader()
        : this(FormatLimits.Default)
    {
    }

    public IReadOnlyCollection<string> Extensions => Types.Keys;

    public static bool IsGroupedTrack(string path) =>
        Types.ContainsKey(Path.GetExtension(path)) && !string.Equals(Path.GetExtension(path), StandaloneExtension, StringComparison.OrdinalIgnoreCase);

    public string GetMediaType(string path) => BookFiles.MediaTypeFor(path, Types);

    public Task<BookReadResult> ReadAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => Read(path), cancellationToken);

    public async Task<byte[]?> ReadCoverAsync(string path, CancellationToken cancellationToken) =>
        (await ReadAsync(path, cancellationToken)).Cover;

    private BookReadResult Read(string path)
    {
        Track track;
        try
        {
            track = new Track(path);
        }
        catch (Exception ex) when (ArchiveFailures.IsReadFailure(ex))
        {
            throw new InvalidBookException("The audio file could not be read.", ex);
        }

        if (track.DurationMs is not > 0 || double.IsNaN(track.DurationMs))
        {
            throw new InvalidBookException("The audio file has no readable audio stream.");
        }

        return new BookReadResult(AudioMetadataMapper.Map(track, path), Cover(track));
    }

    private byte[]? Cover(Track track)
    {
        var pictures = track.EmbeddedPictures;
        var picture = pictures.FirstOrDefault(p => p.PicType == PictureInfo.PIC_TYPE.Front) ?? pictures.FirstOrDefault();
        return picture?.PictureData is { Length: > 0 } data && data.Length <= limits.MaxCoverBytes ? data : null;
    }
}
