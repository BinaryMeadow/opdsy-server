using System.Text.RegularExpressions;

namespace Opdsy.Server.Metadata;

public sealed partial record BookMetadata
{
    public string? Title { get; init; }
    public string? SortTitle { get; init; }
    public string? Subtitle { get; init; }
    public IReadOnlyList<BookContributor> Contributors { get; init; } = [];
    public string? Language { get; init; }
    public string? Publisher { get; init; }
    public string? Description { get; init; }
    public DateOnly? Published { get; init; }
    public IReadOnlyList<BookIdentifier> Identifiers { get; init; } = [];
    public IReadOnlyList<BookSubject> Subjects { get; init; } = [];
    public BookSeries? Series { get; init; }
    public IReadOnlyList<BookGroup> Collections { get; init; } = [];
    public int? NumberOfPages { get; init; }
    public int? WordCount { get; init; }
    public double? Duration { get; init; }
    public string? ReadingProgression { get; init; }
    public bool HasUndecodablePages { get; init; }
    public BookAccessibility? Accessibility { get; init; }
    public IReadOnlyList<BookChapter> Chapters { get; init; } = [];
    public BookTrack? Track { get; init; }
    public BookRating? Rating { get; init; }

    public IEnumerable<BookContributor> GetAuthors() =>
        Contributors.Where(c => c.Role == ContributorRoles.Author);

    public BookMetadata WithFallback(BookMetadata fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return this with
        {
            Title = string.IsNullOrWhiteSpace(Title) || PlaceholderTitle().IsMatch(Title) ? fallback.Title : Title,
            Contributors = GetAuthors().Any() ? Contributors : [.. Contributors, .. fallback.GetAuthors()],
        };
    }

    [GeneratedRegex(@"^\s*(?:untitled|unknown|no title)(?:[\s_-]*(?:document|book))?(?:[\s_-]*\d+)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex PlaceholderTitle();
}

public sealed record BookContributor(string Name, string Role, string? SortAs = null);

public sealed record BookIdentifier(string Value, string? Scheme = null);

public sealed record BookSubject(string Name, string? Scheme = null, string? Code = null);

public sealed record BookSeries(string Name, decimal? Position = null);

public sealed record BookGroup(string Name, string Kind = CollectionKinds.Collection, decimal? Position = null);

public sealed record BookChapter(string Title, double Start);

public sealed record BookRating(double Value, int? Count = null, string? Source = null)
{
    public const double Maximum = 5;
    public const int MaxCount = 100_000_000;
    public const int MaxSource = 64;

    public static bool IsValid(BookRating? value) =>
        value is null || (value.Value is > 0 and <= Maximum && value.Count is null or (> 0 and <= MaxCount) && value.Source is not { Length: > MaxSource });

    public static BookRating? Create(double? value, int? count = null, string? source = null)
    {
        if (value is not { } v || double.IsNaN(v) || v <= 0 || v > Maximum || count is <= 0)
        {
            return null;
        }

        var name = source?.Trim();
        return new BookRating(
            Math.Round(v, 2, MidpointRounding.AwayFromZero),
            count is > MaxCount ? MaxCount : count,
            string.IsNullOrEmpty(name) ? null : name.Length > MaxSource ? name[..MaxSource] : name);
    }
}

public sealed record BookTrack(int? Disc, int? Number, string? Album, bool HasArtwork)
{
    public string? Title { get; init; }
    public int? Bitrate { get; init; }
}

public sealed record BookAccessibility
{
    public IReadOnlyList<string> ConformsTo { get; init; } = [];
    public IReadOnlyList<string> AccessModes { get; init; } = [];
    public IReadOnlyList<IReadOnlyList<string>> AccessModesSufficient { get; init; } = [];
    public IReadOnlyList<string> Features { get; init; } = [];
    public IReadOnlyList<string> Hazards { get; init; } = [];
    public string? Summary { get; init; }
    public string? CertifiedBy { get; init; }
    public string? Credential { get; init; }
    public string? Report { get; init; }

    public bool IsEmpty =>
        ConformsTo.Count == 0 && AccessModes.Count == 0 && AccessModesSufficient.Count == 0 && Features.Count == 0
        && Hazards.Count == 0 && Summary is null && CertifiedBy is null && Credential is null && Report is null;

    public static BookAccessibility ForModes(params string[] modes) => new()
    {
        AccessModes = modes,
        AccessModesSufficient = [.. modes.Select<string, IReadOnlyList<string>>(m => [m])],
    };
}

public sealed record BookReadResult(BookMetadata Metadata, byte[]? Cover);

public static class CollectionKinds
{
    public const string Collection = "collection";
    public const string StoryArc = "storyArc";
}

public static class ReadingProgressions
{
    public const string LeftToRight = "ltr";
    public const string RightToLeft = "rtl";
}

public static class ContributorRoles
{
    public const string Author = "author";
    public const string Translator = "translator";
    public const string Editor = "editor";
    public const string Illustrator = "illustrator";
    public const string Artist = "artist";
    public const string Narrator = "narrator";
    public const string Colourist = "colorist";
    public const string Letterer = "letterer";
    public const string Penciler = "penciler";
    public const string Inker = "inker";
    public const string Contributor = "contributor";

    private static readonly Dictionary<string, string> MarcRelators = new(StringComparer.OrdinalIgnoreCase)
    {
        ["aut"] = Author,
        ["cre"] = Author,
        ["trl"] = Translator,
        ["edt"] = Editor,
        ["ill"] = Illustrator,
        ["art"] = Artist,
        ["nrt"] = Narrator,
        ["clr"] = Colourist,
    };

    public static string FromMarcRelator(string? code, string fallback) =>
        code is not null && MarcRelators.TryGetValue(code.Trim(), out var role) ? role : fallback;
}
