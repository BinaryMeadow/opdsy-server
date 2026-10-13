using System.Globalization;
using System.Text.RegularExpressions;

namespace Opdsy.Server.Metadata.Text;

public sealed partial class PlainTextBookReader : IBookReader
{
    private const int HeaderLines = 120;

    public IReadOnlyCollection<string> Extensions { get; } = [".txt"];

    public string GetMediaType(string path) => MediaTypes.PlainText;

    public Task<BookReadResult> ReadAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => new BookReadResult(Read(path), null), cancellationToken);

    public Task<byte[]?> ReadCoverAsync(string path, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);

    internal static BookMetadata Parse(string text)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in text.Split('\n').Take(HeaderLines))
        {
            var match = HeaderLine().Match(line);
            if (match.Success)
            {
                fields.TryAdd(match.Groups["key"].Value, match.Groups["value"].Value.Trim());
            }
        }

        return new BookMetadata
        {
            Title = Get(fields, "Title"),
            Contributors =
            [
                .. BookFiles.SplitList(Get(fields, "Author"), ';', '&').Select(a => new BookContributor(a, ContributorRoles.Author)),
                .. BookFiles.SplitList(Get(fields, "Translator"), ';', '&').Select(a => new BookContributor(a, ContributorRoles.Translator)),
                .. BookFiles.SplitList(Get(fields, "Editor"), ';', '&').Select(a => new BookContributor(a, ContributorRoles.Editor)),
            ],
            Language = Language(Get(fields, "Language")),
            Published = ReleaseDate(Get(fields, "Release Date") ?? Get(fields, "Original publication")),
        };
    }

    internal static string? Language(string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value.Length is 2 or 3 && value.All(char.IsAsciiLetter))
        {
            return value.ToLowerInvariant();
        }

        return CultureInfo.GetCultures(CultureTypes.NeutralCultures)
            .FirstOrDefault(c => string.Equals(c.EnglishName, value, StringComparison.OrdinalIgnoreCase))?.Name is { Length: > 0 } name ? name : null;
    }

    private static BookMetadata Read(string path)
    {
        try
        {
            return Parse(TextHead.Read(path));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            throw new InvalidBookException("The text file could not be read.", ex);
        }
    }

    private static DateOnly? ReleaseDate(string? value)
    {
        var cleaned = value is null ? null : EbookSuffix().Replace(value, "").Trim();
        if (cleaned is null)
        {
            return null;
        }

        string[] formats = ["MMMM d, yyyy", "MMMM yyyy", "MMM d, yyyy", "yyyy-MM-dd", "yyyy"];
        return DateOnly.TryParseExact(cleaned, formats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var date)
            ? date
            : Epub.EpubMetadataMapper.ParseDate(cleaned);
    }

    private static string? Get(Dictionary<string, string> fields, string key) =>
        fields.TryGetValue(key, out var value) ? BookFiles.Trim(value) : null;

    [GeneratedRegex(@"^\s*(?<key>Title|Author|Translator|Editor|Language|Release Date|Original publication)\s*:\s*(?<value>.{1,500})$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex HeaderLine();

    [GeneratedRegex(@"\s*\[.*$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex EbookSuffix();
}
