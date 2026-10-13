using ATL;

namespace Opdsy.Server.Metadata.Audio;

internal static class AudioMetadataMapper
{
    public const int MaxChapters = 5000;

    public static BookMetadata Map(Track track, string path)
    {
        var trackTitle = BookFiles.Trim(track.Title) ?? Path.GetFileNameWithoutExtension(path);
        var series = BookFiles.Trim(track.SeriesTitle);
        return new BookMetadata
        {
            Title = BookFiles.Trim(track.Album) ?? trackTitle,
            Contributors =
            [
                .. People(BookFiles.Trim(track.AlbumArtist) ?? track.Artist, ContributorRoles.Author),
                .. People(track.Composer, ContributorRoles.Narrator),
            ],
            Language = BookFiles.Trim(track.Language),
            Publisher = BookFiles.Trim(track.Publisher),
            Description = DescriptionSanitiser.FromPlainText(BookFiles.Trim(track.LongDescription) ?? BookFiles.Trim(track.Description) ?? BookFiles.Trim(track.Comment)),
            Published = Date(track),
            Subjects = [.. BookFiles.SplitList(track.Genre, ';', ',').Select(g => new BookSubject(g))],
            Series = series is null ? null : new BookSeries(series, decimal.TryParse(track.SeriesPart, System.Globalization.CultureInfo.InvariantCulture, out var part) ? part : null),
            Duration = Math.Round(track.DurationMs / 1000d, 3),
            Accessibility = BookAccessibility.ForModes("auditory"),
            Chapters = Chapters(track, trackTitle),
            Track = new BookTrack(track.DiscNumber is > 0 ? track.DiscNumber : null, track.TrackNumber is > 0 ? track.TrackNumber : null, BookFiles.Trim(track.Album), track.EmbeddedPictures.Count > 0)
            {
                Title = trackTitle,
                Bitrate = track.Bitrate > 0 ? track.Bitrate : null,
            },
        };
    }

    private static IEnumerable<BookContributor> People(string? value, string role) =>
        BookFiles.SplitList(value, ';', '/', '&').Select(n => new BookContributor(n, role));

    private static DateOnly? Date(Track track)
    {
        var date = track.PublishingDate ?? track.Date;
        if (date is { } value && value.Year > 1)
        {
            return DateOnly.FromDateTime(value);
        }

        return track.Year is > 0 and < 10000 ? new DateOnly(track.Year.Value, 1, 1) : null;
    }

    private static List<BookChapter> Chapters(Track track, string trackTitle)
    {
        var chapters = track.Chapters?
            .Take(MaxChapters)
            .Select((c, i) => new BookChapter(BookFiles.Trim(c.Title) ?? $"Chapter {i + 1}", Math.Round(c.StartTime / 1000d, 3)))
            .ToList() ?? [];
        return chapters.Count > 0 ? chapters : [new BookChapter(trackTitle, 0)];
    }
}
