using System.Globalization;
using System.Text;

namespace Opdsy.Server.Metadata.Online;

public static class TextSimilarity
{
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal) { "the", "a", "an", "and", "of", "le", "la", "les", "el", "der", "die", "das" };

    public static string Normalise(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }

        var builder = new StringBuilder(value.Length);
        var space = false;
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                if (space && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(char.ToLowerInvariant(c));
                space = false;
            }
            else
            {
                space = true;
            }
        }

        return builder.ToString();
    }

    public static IReadOnlyList<string> Tokens(string? value) =>
        [.. Normalise(value).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => !StopWords.Contains(t))];

    public static double Similarity(string? left, string? right)
    {
        var a = Normalise(left);
        var b = Normalise(right);
        if (a.Length == 0 || b.Length == 0)
        {
            return 0;
        }

        if (a == b)
        {
            return 1;
        }

        var tokens = Dice(Tokens(a), Tokens(b));
        var edits = 1 - ((double)Levenshtein(a, b) / Math.Max(a.Length, b.Length));
        return Math.Clamp(Math.Max(tokens, edits * 0.9), 0, 1);
    }

    public static double Dice(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (left.Count == 0 || right.Count == 0)
        {
            return 0;
        }

        var remaining = right.ToList();
        var shared = 0;
        foreach (var token in left)
        {
            var index = remaining.IndexOf(token);
            if (index >= 0)
            {
                shared++;
                remaining.RemoveAt(index);
            }
        }

        return 2.0 * shared / (left.Count + right.Count);
    }

    public static int Levenshtein(string left, string right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (left.Length > 256 || right.Length > 256)
        {
            return Math.Max(left.Length, right.Length);
        }

        var previous = new int[right.Length + 1];
        var current = new int[right.Length + 1];
        for (var j = 0; j <= right.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= right.Length; j++)
            {
                var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }

    public static double AuthorOverlap(IReadOnlyList<string> expected, IReadOnlyList<string> actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        if (expected.Count == 0 || actual.Count == 0)
        {
            return 0;
        }

        var best = expected.Select(e => actual.Max(a => AuthorSimilarity(e, a))).ToList();
        return best.Average();
    }

    public static double AuthorSimilarity(string left, string right)
    {
        var a = AuthorKey(left);
        var b = AuthorKey(right);
        if (a.Count == 0 || b.Count == 0)
        {
            return 0;
        }

        if (a.SequenceEqual(b))
        {
            return 1;
        }

        var surname = string.Equals(a[^1], b[^1], StringComparison.Ordinal) ? 0.6 : 0;
        return Math.Max(surname + (0.4 * Dice(a, b)), Dice(a, b));
    }

    public static IReadOnlyList<string> AuthorKey(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return [];
        }

        var text = name.Trim();
        var comma = text.IndexOf(',', StringComparison.Ordinal);
        if (comma > 0 && comma < text.Length - 1)
        {
            text = text[(comma + 1)..].Trim() + " " + text[..comma].Trim();
        }

        return [.. Normalise(text).Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }
}
