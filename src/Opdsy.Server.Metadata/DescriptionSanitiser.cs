using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Ganss.Xss;
using Markdig;

namespace Opdsy.Server.Metadata;

public static partial class DescriptionSanitiser
{
    public const int MaxInputLength = 256 * 1024;

    private static readonly string[] AllowedTags =
    [
        "p", "br", "b", "strong", "i", "em", "u", "ul", "ol", "li", "blockquote", "a", "div", "span",
        "h1", "h2", "h3", "h4", "h5", "h6", "hr", "cite", "q", "sub", "sup", "small", "code", "pre",
    ];

    private static readonly HtmlSanitizer Html = CreateHtml();
    private static readonly HtmlSanitizer Text = CreateText();
    private static readonly MarkdownPipeline MarkdownText = new MarkdownPipelineBuilder().DisableHtml().UseSoftlineBreakAsHardlineBreak().Build();

    public static string? Sanitise(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        var input = html.Length > MaxInputLength ? html[..MaxInputLength] : html;
        var result = Html.Sanitize(input).Trim();
        return ToPlainText(result) is null ? null : result;
    }

    public static string? FromPlainText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var input = text.Length > MaxInputLength ? text[..MaxInputLength] : text;
        var paragraphs = ParagraphBreak().Split(input.Replace("\r\n", "\n", StringComparison.Ordinal).Trim());
        if (HtmlMarkup().IsMatch(input))
        {
            return Sanitise(BlockMarkup().IsMatch(input) ? input : string.Concat(paragraphs.Select(p => $"<p>{p.Trim()}</p>")));
        }

        var builder = new StringBuilder();
        foreach (var paragraph in paragraphs)
        {
            var cleaned = WhitespaceRun().Replace(paragraph, " ").Trim();
            if (cleaned.Length > 0)
            {
                builder.Append("<p>").Append(WebUtility.HtmlEncode(cleaned)).Append("</p>");
            }
        }

        return builder.Length == 0 ? null : builder.ToString();
    }

    public static string? FromMarkdown(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return null;
        }

        var input = markdown.Length > MaxInputLength ? markdown[..MaxInputLength] : markdown;
        return HtmlMarkup().IsMatch(input) ? FromPlainText(input) : Sanitise(Markdown.ToHtml(input, MarkdownText));
    }

    public static string? ToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        var input = html.Length > MaxInputLength ? html[..MaxInputLength] : html;
        var stripped = Text.Sanitize(BlockBoundary().Replace(input, " $0"));
        var text = WhitespaceRun().Replace(WebUtility.HtmlDecode(stripped), " ").Trim();
        return text.Length == 0 ? null : text;
    }

    private static HtmlSanitizer CreateHtml()
    {
        var sanitizer = new HtmlSanitizer { AllowDataAttributes = false, KeepChildNodes = false };
        sanitizer.AllowedTags.Clear();
        sanitizer.AllowedTags.UnionWith(AllowedTags);
        sanitizer.AllowedAttributes.Clear();
        sanitizer.AllowedAttributes.Add("href");
        sanitizer.UriAttributes.Clear();
        sanitizer.UriAttributes.Add("href");
        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.UnionWith(["http", "https", "mailto"]);
        sanitizer.AllowedCssProperties.Clear();
        sanitizer.AllowedAtRules.Clear();
        sanitizer.AllowedClasses.Clear();
        return sanitizer;
    }

    private static HtmlSanitizer CreateText()
    {
        var sanitizer = CreateHtml();
        sanitizer.AllowedTags.Clear();
        sanitizer.AllowedAttributes.Clear();
        sanitizer.KeepChildNodes = true;
        sanitizer.RemovingTag += (_, e) =>
        {
            if (e.Tag.LocalName is "script" or "style" or "template" or "noscript" or "iframe" or "object" or "svg" or "math")
            {
                e.Tag.TextContent = "";
            }
        };
        return sanitizer;
    }

    [GeneratedRegex(@"</?(?:p|br|b|strong|i|em|u|ul|ol|li|div|span|blockquote|h[1-6])\b[^<>]*>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex HtmlMarkup();

    [GeneratedRegex(@"<(?:p|br|div|ul|ol|li|blockquote|h[1-6])\b[^<>]*>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex BlockMarkup();

    [GeneratedRegex(@"\n\s*\n", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ParagraphBreak();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex WhitespaceRun();

    [GeneratedRegex(@"<(?:br|/p|/div|/li|/h[1-6]|/blockquote)\b[^>]*>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex BlockBoundary();
}
