using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Opdsy.Server.Data.Search;

public static partial class SearchText
{
    public const int MaximumDescriptionLength = 10_000;

    public static string Normalise(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        try
        {
            return text.Normalize(NormalizationForm.FormKC);
        }
        catch (ArgumentException)
        {
            return text;
        }
    }

    public static string Prepare(string? text)
    {
        var normalised = Normalise(text);
        if (normalised.Length == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(normalised.Length + 16);
        Span<char> buffer = stackalloc char[2];
        foreach (var rune in normalised.EnumerateRunes())
        {
            var written = rune.EncodeToUtf16(buffer);
            if (IsUnsegmented(rune))
            {
                builder.Append(' ').Append(buffer[..written]).Append(' ');
            }
            else
            {
                builder.Append(buffer[..written]);
            }
        }

        return builder.ToString();
    }

    public static string PlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var text = WebUtility.HtmlDecode(Tags().Replace(html, " "));
        text = Whitespace().Replace(text, " ").Trim();
        return text.Length > MaximumDescriptionLength ? text[..MaximumDescriptionLength] : text;
    }

    public static bool IsUnsegmented(Rune rune)
    {
        var value = rune.Value;
        return value switch
        {
            >= 0x2E80 and <= 0x2FDF => true,
            >= 0x3005 and <= 0x3007 => true,
            >= 0x3021 and <= 0x3029 => true,
            >= 0x3040 and <= 0x31FF => true,
            >= 0x3400 and <= 0x4DBF => true,
            >= 0x4E00 and <= 0x9FFF => true,
            >= 0xA960 and <= 0xA97F => true,
            >= 0xAC00 and <= 0xD7FF => true,
            >= 0xF900 and <= 0xFAFF => true,
            >= 0xFF66 and <= 0xFF9F => true,
            >= 0x20000 and <= 0x323AF => true,
            _ => false,
        };
    }

    [GeneratedRegex("<[^>]*>", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Whitespace();
}
