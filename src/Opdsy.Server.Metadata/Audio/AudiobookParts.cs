namespace Opdsy.Server.Metadata.Audio;

public static class AudiobookParts
{
    public static bool IsPart(string path) =>
        string.Equals(Path.GetExtension(path), AudioBookReader.StandaloneExtension, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<IReadOnlyList<AudiobookTrack>> Partition(IEnumerable<AudiobookTrack> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var books = new List<IReadOnlyList<AudiobookTrack>>();
        foreach (var album in files.GroupBy(Album, StringComparer.OrdinalIgnoreCase))
        {
            var members = album.ToList();
            if (album.Key.Length > 0 && members.Count > 1 && Numbered(members))
            {
                books.Add(AudiobookAssembler.Order(members));
            }
            else
            {
                books.AddRange(members.Select<AudiobookTrack, IReadOnlyList<AudiobookTrack>>(m => [m]));
            }
        }

        return [.. books.OrderBy(b => Path.GetFileName(b[0].RelativePath), NaturalSortComparer.Instance)];
    }

    private static string Album(AudiobookTrack file) => file.Result?.Metadata.Track?.Album?.Trim() ?? "";

    private static bool Numbered(List<AudiobookTrack> members)
    {
        var numbers = members.Select(m => m.Result!.Metadata.Track!).Select(t => (t.Disc, t.Number)).ToList();
        return numbers.All(n => n.Disc is not null || n.Number is not null) && numbers.Distinct().Count() == numbers.Count;
    }
}
