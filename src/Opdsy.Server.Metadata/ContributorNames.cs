using System.Text;

namespace Opdsy.Server.Metadata;

public static class ContributorNames
{
    private static readonly string[] Joiners = [", ", " & ", " and ", ","];

    public static IEnumerable<string> Split(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            yield break;
        }

        foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var names = part.Split(Joiners, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (names.Length > 1 && names.All(IsFullName))
            {
                foreach (var name in names)
                {
                    yield return name;
                }
            }
            else
            {
                yield return part;
            }
        }
    }

    public static string Key(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "";
        }

        var builder = new StringBuilder(name.Length);
        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return builder.ToString();
    }

    public static string OrderlessKey(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "";
        }

        var words = new List<string>();
        var builder = new StringBuilder(name.Length);
        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
            }
            else if (char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark && c != '\'' && c != '\u2019' && builder.Length > 0)
            {
                words.Add(builder.ToString());
                builder.Clear();
            }
        }

        if (builder.Length > 0)
        {
            words.Add(builder.ToString());
        }

        words.Sort(StringComparer.Ordinal);
        return string.Join(' ', words);
    }

    public static string? Surname(string? name)
    {
        var words = name?.Split([' ', '.'], StringSplitOptions.RemoveEmptyEntries);
        return words is { Length: > 0 } ? words[^1] : null;
    }

    private static bool IsFullName(string value) =>
        value.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: >= 2 } words
        && words.Count(w => w.Any(char.IsLetter)) >= 2
        && !words.Any(w => w.Equals("and", StringComparison.OrdinalIgnoreCase));
}
