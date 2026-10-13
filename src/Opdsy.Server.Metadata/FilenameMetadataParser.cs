using System.Text.RegularExpressions;

namespace Opdsy.Server.Metadata;

public static partial class FilenameMetadataParser
{
    public static BookMetadata Parse(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        var normalised = relativePath.Replace('\\', '/');
        var stem = Clean(Path.GetFileNameWithoutExtension(normalised));
        var match = AuthorTitlePattern().Match(stem);
        if (match.Success)
        {
            return Build(match.Groups["title"].Value, SplitAuthors(match.Groups["author"].Value));
        }

        var parent = Path.GetFileName(Path.GetDirectoryName(normalised) ?? "");
        return Build(stem, string.IsNullOrWhiteSpace(parent) ? [] : SplitAuthors(Clean(parent)));
    }

    private static BookMetadata Build(string title, IEnumerable<string> authors) => new()
    {
        Title = title.Trim(),
        Contributors = [.. authors.Select(a => new BookContributor(a, ContributorRoles.Author))],
    };

    private static IEnumerable<string> SplitAuthors(string value) =>
        AuthorSeparatorPattern().Split(value).Select(a => a.Trim()).Where(a => a.Length > 0);

    private static string Clean(string value) => WhitespacePattern().Replace(value.Replace('_', ' '), " ").Trim();

    [GeneratedRegex(@"^(?<author>.+?)\s+-\s+(?<title>.+)$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AuthorTitlePattern();

    [GeneratedRegex(@"\s*(?:&|;|\band\b)\s*", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AuthorSeparatorPattern();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex WhitespacePattern();
}
