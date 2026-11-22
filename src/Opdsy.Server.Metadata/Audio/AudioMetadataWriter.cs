using ATL;

namespace Opdsy.Server.Metadata.Audio;

public static class AudioMetadataWriter
{
    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".m4b"] = "audio/mp4",
        [".m4a"] = "audio/mp4",
        [".mp3"] = "audio/mpeg",
    };

    public static bool Supports(string path) => Types.ContainsKey(Path.GetExtension(path));

    public static Task<IReadOnlyList<string>> WriteAsync(string path, BookMetadataUpdate update, bool groupedTrack, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(update);
        var mediaType = Types.TryGetValue(Path.GetExtension(path), out var type) ? type : throw new InvalidBookException("The audio format cannot be updated.");
        return MetadataFileWriter.ReplaceAsync(
            path,
            async temp =>
            {
                await MetadataFileWriter.CopyAsync(path, temp, cancellationToken);
                await using var stream = new FileStream(temp, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                var track = new Track(stream, mediaType);
                var written = Apply(track, update, groupedTrack);
                if (!await track.SaveAsync())
                {
                    throw new InvalidBookException("The audio tags could not be written.");
                }

                return written;
            },
            cancellationToken);
    }

    internal static IReadOnlyList<string> Apply(Track track, BookMetadataUpdate update, bool groupedTrack)
    {
        var written = new List<string>();
        if (update.Title is { } title)
        {
            track.Album = title;
            if (!groupedTrack)
            {
                track.Title = title;
            }

            written.Add("title");
        }

        if (update.Authors is { Count: > 0 } authors)
        {
            track.AlbumArtist = string.Join("; ", authors);
            track.Artist = track.AlbumArtist;
            written.Add("authors");
        }

        if (MetadataFileWriter.PlainText(update.Description) is { } description)
        {
            track.Description = description;
            track.LongDescription = description;
            written.Add("description");
        }

        written.AddRange(ApplyDetails(track, update));
        return written;
    }

    private static IEnumerable<string> ApplyDetails(Track track, BookMetadataUpdate update)
    {
        if (update.Publisher is { } publisher)
        {
            track.Publisher = publisher;
            yield return "publisher";
        }

        if (update.Published is { } published)
        {
            var date = published.ToDateTime(TimeOnly.MinValue);
            track.PublishingDate = date;
            track.Date = date;
            yield return "published";
        }

        if (update.Language is { } language)
        {
            track.Language = language;
            yield return "language";
        }

        if (update.Series is { } series)
        {
            track.SeriesTitle = series;
            track.SeriesPart = update.SeriesPosition is { } position ? MetadataFileWriter.Number(position) : "";
            yield return "series";
        }

        if (update.Tags is { Count: > 0 } tags)
        {
            track.Genre = string.Join("; ", tags);
            yield return "tags";
        }
    }
}
