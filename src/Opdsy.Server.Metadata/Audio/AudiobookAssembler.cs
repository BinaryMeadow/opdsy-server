namespace Opdsy.Server.Metadata.Audio;

public sealed record AudiobookTrack(string RelativePath, BookReadResult? Result);

public static class AudiobookAssembler
{
    public static IReadOnlyList<AudiobookTrack> Order(IEnumerable<AudiobookTrack> tracks)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        return [.. tracks
            .OrderBy(t => t.Result?.Metadata.Track?.Disc ?? int.MaxValue)
            .ThenBy(t => t.Result?.Metadata.Track?.Number ?? int.MaxValue)
            .ThenBy(t => Path.GetFileName(t.RelativePath), NaturalSortComparer.Instance)];
    }

    public static BookReadResult Combine(IReadOnlyList<AudiobookTrack> ordered, string directoryName)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        var readable = ordered.Where(t => t.Result is not null).Select(t => t.Result!).ToList();
        var first = readable.FirstOrDefault()?.Metadata ?? new BookMetadata();
        var album = readable.Select(r => r.Metadata.Track?.Album).FirstOrDefault(a => a is not null);
        var chapters = new List<BookChapter>();
        var offset = 0d;
        foreach (var track in ordered)
        {
            var metadata = track.Result?.Metadata;
            var title = Path.GetFileNameWithoutExtension(track.RelativePath);
            chapters.AddRange(metadata is null ? [new BookChapter(title, offset)] : metadata.Chapters.Select(c => c with { Start = Math.Round(c.Start + offset, 3) }));
            offset += metadata?.Duration ?? 0;
        }

        var metadataResult = first with
        {
            Title = album ?? BookFiles.Trim(directoryName),
            Contributors = readable.Select(r => r.Metadata.Contributors).FirstOrDefault(c => c.Count > 0) ?? [],
            Description = readable.Select(r => r.Metadata.Description).FirstOrDefault(d => d is not null),
            Duration = offset > 0 ? Math.Round(offset, 3) : null,
            Chapters = chapters,
            Accessibility = BookAccessibility.ForModes("auditory"),
            Track = null,
        };
        return new BookReadResult(metadataResult, readable.Select(r => r.Cover).FirstOrDefault(c => c is not null));
    }
}
