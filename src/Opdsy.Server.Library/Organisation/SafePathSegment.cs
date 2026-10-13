using System.Globalization;
using System.Text;

namespace Opdsy.Server.Library.Organisation;

public static class SafePathSegment
{
    public const int MaxBytes = 120;
    public const string Fallback = "Untitled";

    private static readonly HashSet<string> ReservedNames = BuildReservedNames();

    public static string Sanitise(string? value, string fallback = Fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        var text = Collapse(Replace((value ?? "").Normalize(NormalizationForm.FormC)));
        text = TrimDots(text);
        text = Truncate(text, MaxBytes);
        text = TrimDots(text);
        if (text.Length == 0)
        {
            return fallback;
        }

        return IsReserved(text) ? "_" + text : text;
    }

    public static bool IsReserved(string segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        var stem = segment.Split('.')[0].TrimEnd(' ');
        return ReservedNames.Contains(stem);
    }

    public static string Truncate(string value, int maxBytes)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (Encoding.UTF8.GetByteCount(value) <= maxBytes)
        {
            return value;
        }

        var builder = new StringBuilder();
        var bytes = 0;
        var elements = StringInfo.GetTextElementEnumerator(value);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            var size = Encoding.UTF8.GetByteCount(element);
            if (bytes + size > maxBytes)
            {
                break;
            }

            builder.Append(element);
            bytes += size;
        }

        return builder.ToString();
    }

    private static string Replace(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (char.IsControl(c) || char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                builder.Append(' ');
            }
            else
            {
                builder.Append(c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : c);
            }
        }

        return builder.ToString();
    }

    private static string Collapse(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string TrimDots(string value) => value.Trim().TrimStart('.').TrimEnd('.', ' ').Trim();

    private static HashSet<string> BuildReservedNames()
    {
        var names = new HashSet<string>(["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$"], StringComparer.OrdinalIgnoreCase);
        foreach (var digit in "0123456789\u00b9\u00b2\u00b3")
        {
            names.Add("COM" + digit);
            names.Add("LPT" + digit);
        }

        return names;
    }
}
