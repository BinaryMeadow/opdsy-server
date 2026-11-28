using System.Net;
using System.Text.RegularExpressions;

namespace Opdsy.Server.Metadata;

public static partial class WordCounter
{
    public static int CountHtml(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        var body = Body().Match(html) is { Success: true } match ? match.Value : html;
        return Word().Count(WebUtility.HtmlDecode(Tag().Replace(Hidden().Replace(body, " "), " ")));
    }

    [GeneratedRegex(@"<body\b.*", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Body();

    [GeneratedRegex(@"<(script|style|head)\b.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Hidden();

    [GeneratedRegex(@"<[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:['’\-][\p{L}\p{N}]+)*", RegexOptions.CultureInvariant)]
    private static partial Regex Word();
}
