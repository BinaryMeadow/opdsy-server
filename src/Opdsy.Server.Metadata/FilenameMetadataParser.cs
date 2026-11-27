using System.Text.RegularExpressions;

namespace Opdsy.Server.Metadata;

public static partial class FilenameMetadataParser
{
    public static BookMetadata Parse(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        var stem = Clean(Path.GetFileNameWithoutExtension(relativePath.Replace('\\', '/')));
        var match = AuthorTitlePattern().Match(stem);
        if (!match.Success)
        {
            return Build(stem, []);
        }

        var author = match.Groups["author"].Value;
        return NumberPattern().IsMatch(author) || SeriesPositionPattern().IsMatch(author) ? Build(match.Groups["title"].Value, []) : Build(match.Groups["title"].Value, SplitAuthors(author));
    }

    private static BookMetadata Build(string title, IEnumerable<string> authors) => new()
    {
        Title = title.Trim(),
        Contributors = ContributorNames.Clean([.. authors.Select(a => new BookContributor(a, ContributorRoles.Author))]),
    };

    private static IEnumerable<string> SplitAuthors(string value) =>
        AuthorSeparatorPattern().Split(value).Select(a => a.Trim()).Where(a => a.Length > 0);

    private static string Clean(string value) => WhitespacePattern().Replace(value.Replace('_', ' '), " ").Trim();

    [GeneratedRegex(@"^(?<author>.+?)\s+-\s+(?<title>.+)$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AuthorTitlePattern();

    [GeneratedRegex(@"^(?:#|no\.?|vol(?:ume)?\.?|book|part|issue|chapter|ch\.?|t\.?)?\s*\d+(?:\.\d+)?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"\s\d+(?:\.\d+)?$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SeriesPositionPattern();

    [GeneratedRegex(@"\s*(?:&|;|\band\b)\s*", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AuthorSeparatorPattern();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex WhitespacePattern();
}
