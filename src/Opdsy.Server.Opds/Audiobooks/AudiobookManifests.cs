using System.Globalization;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Opds.Feeds;
using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Models;

namespace Opdsy.Server.Opds.Audiobooks;

internal sealed record AudiobookTrack(LibraryFile File, int Index, double Start)
{
    public double Duration => File.Duration ?? 0;

    public double End => Start + Duration;
}

internal static class AudiobookManifests
{
    public const double SampleSeconds = 300;

    public static IReadOnlyList<AudiobookTrack> Tracks(IEnumerable<LibraryFile> files)
    {
        var ordered = files
            .Where(f => !f.IsMissing && f.Library is not { IsOffline: true } && OpdsMediaTypes.IsAudio(f.MediaType) && f.Duration is > 0)
            .OrderBy(f => f.Position)
            .ThenBy(f => f.Id)
            .ToList();
        var tracks = new List<AudiobookTrack>(ordered.Count);
        var start = 0d;
        foreach (var file in ordered)
        {
            tracks.Add(new AudiobookTrack(file, tracks.Count, start));
            start += file.Duration!.Value;
        }

        return tracks;
    }

    public static AudiobookTrack? SampleBoundary(IReadOnlyList<AudiobookTrack> tracks) =>
        tracks.FirstOrDefault(t => t.Start < SampleSeconds && t.End > SampleSeconds);

    public static bool CanPackage(IReadOnlyList<AudiobookTrack> tracks) => tracks.Count >= 2;

    public static bool HasSample(IReadOnlyList<AudiobookTrack> tracks) =>
        tracks.Count > 0 && (SampleBoundary(tracks) is not { } boundary || string.Equals(boundary.File.MediaType, OpdsMediaTypes.Mp3, StringComparison.OrdinalIgnoreCase));

    public static DateTimeOffset Modified(Publication publication, IReadOnlyList<AudiobookTrack> tracks) =>
        HttpCaching.Truncate(tracks.Select(t => t.File.LastModified).Append(publication.Modified).Max());

    public static AudiobookManifest Build(Publication publication, IReadOnlyList<AudiobookTrack> tracks, AudiobookContent content)
    {
        var readingOrder = tracks.Select(t => new OpdsLink
        {
            Href = content.Href(t),
            Type = t.File.MediaType,
            Title = string.IsNullOrWhiteSpace(t.File.TrackTitle) ? null : t.File.TrackTitle,
            Duration = content.Duration(t),
            Bitrate = t.File.Bitrate is > 0 ? t.File.Bitrate : null,
        }).ToList();
        var end = tracks.Count == 0 ? 0 : tracks[^1].Start + content.Duration(tracks[^1]);
        var roles = publication.Contributors
            .Where(c => c.Contributor is not null)
            .OrderBy(c => c.Position).ThenBy(c => c.ContributorId)
            .ToLookup(c => c.Role, StringComparer.Ordinal);
        return new AudiobookManifest
        {
            Metadata = new AudiobookMetadata
            {
                ConformsTo = OpdsMediaTypes.AudiobookProfile,
                Identifier = publication.Identifier,
                Title = publication.Title,
                Author = Names(roles["author"]),
                Narrator = Names(roles["narrator"]),
                Language = PublicationMapper.NormaliseLanguage(publication.Language),
                Publisher = publication.Publisher,
                Published = publication.Published,
                Modified = Modified(publication, tracks),
                Description = publication.Description,
                Duration = Math.Round(end, 3),
            },
            Links = content.Links,
            ReadingOrder = readingOrder,
            Toc = Toc(tracks, readingOrder, content.Chapters, end),
        };
    }

    public static List<OpdsLink> Toc(IReadOnlyList<AudiobookTrack> tracks, IReadOnlyList<OpdsLink> readingOrder, IReadOnlyList<AudiobookChapter> chapters, double end)
    {
        var toc = new List<OpdsLink>();
        foreach (var chapter in chapters.Where(c => c.Start >= 0 && c.Start < end && !string.IsNullOrWhiteSpace(c.Title)).OrderBy(c => c.Start))
        {
            var track = tracks.LastOrDefault(t => t.Start <= chapter.Start);
            if (track is null)
            {
                continue;
            }

            var local = chapter.Start - track.Start;
            var href = readingOrder[track.Index].Href;
            toc.Add(new OpdsLink { Href = local >= 0.001 ? href + "#t=" + local.ToString("0.###", CultureInfo.InvariantCulture) : href, Title = chapter.Title.Trim() });
        }

        if (toc.Count > 0)
        {
            return toc;
        }

        return [.. tracks.Select(t => new OpdsLink
        {
            Href = readingOrder[t.Index].Href,
            Title = string.IsNullOrWhiteSpace(t.File.TrackTitle) ? "Track " + (t.Index + 1).ToString(CultureInfo.InvariantCulture) : t.File.TrackTitle,
        })];
    }

    private static List<ContributorObject>? Names(IEnumerable<PublicationContributor> contributors)
    {
        var list = contributors.Select(c => new ContributorObject { Name = c.Contributor!.Name, SortAs = c.Contributor.SortAs }).ToList();
        return list.Count == 0 ? null : list;
    }
}

internal sealed record AudiobookContent(
    Func<AudiobookTrack, string> Href,
    Func<AudiobookTrack, double> Duration,
    IReadOnlyList<AudiobookChapter> Chapters,
    IReadOnlyList<OpdsLink>? Links);
