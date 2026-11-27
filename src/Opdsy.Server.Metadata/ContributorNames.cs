using System.Text;
using System.Text.RegularExpressions;

namespace Opdsy.Server.Metadata;

public static partial class ContributorNames
{
    private static readonly string[] Joiners = [", ", " & ", " and ", ","];
    private static readonly HashSet<string> Placeholders = new(StringComparer.OrdinalIgnoreCase) { "unknown", "unknown author", "unknown authors" };
    private static readonly HashSet<string> Particles = new(StringComparer.OrdinalIgnoreCase) { "al", "da", "de", "del", "della", "den", "der", "di", "dos", "du", "el", "la", "le", "mac", "saint", "st", "st.", "ten", "ter", "van", "von" };
    private static readonly HashSet<string> Suffixes = new(StringComparer.OrdinalIgnoreCase) { "jr", "jr.", "sr", "sr.", "ii", "iii", "iv", "phd", "ph.d.", "md", "ed", "ed.", "eds", "eds.", "editor", "editors", "inc", "inc.", "ltd", "ltd.", "llc", "plc", "corp", "corp.", "co", "co.", "press", "publishing", "books", "sir", "dame", "lord", "lady", "dr", "dr.", "mr", "mr.", "mrs", "mrs.", "ms", "ms." };

    public static IReadOnlyList<BookContributor> Clean(IReadOnlyList<BookContributor> contributors) =>
        [.. contributors.SelectMany(Separate).Where(c => !IsSoftwareCredit(c.Name) && !Placeholders.Contains(c.Name)).Select(Uninvert)];

    private static IEnumerable<BookContributor> Separate(BookContributor contributor)
    {
        var names = contributor.Name.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return names.Length == 1
            ? [contributor with { Name = names[0] }]
            : names.Select(n => contributor with { Name = n, SortAs = null });
    }

    public static bool IsSoftwareCredit(string? name) =>
        name is not null && (SoftwareCredit().IsMatch(name) || WebAddress().IsMatch(name));

    private static BookContributor Uninvert(BookContributor contributor)
    {
        var name = contributor.Name.Trim();
        var parts = name.Split(',');
        if (parts.Length != 2 || name.IndexOfAny([';', '&', '(', '[']) >= 0 || name.Any(char.IsDigit) || name.Contains(" and ", StringComparison.OrdinalIgnoreCase))
        {
            return contributor;
        }

        var surname = parts[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var given = parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (surname.Length == 0 || given.Length is 0 or > 3 || given.Any(Suffixes.Contains) || !surname[..^1].All(Particles.Contains) || !given.Concat(surname).All(w => Particles.Contains(w) || char.IsUpper(w[0])))
        {
            return contributor;
        }

        return contributor with { Name = string.Join(' ', given.Concat(surname)), SortAs = contributor.SortAs ?? name };
    }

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

    [GeneratedRegex(@"^(?:(?:calibre|epubmerge|jutoh|ecore|scrivener|sigil|ScribdMpubToEpubConverter|smashwords|ebook architects)\b|HASH\(0x[0-9a-f]+\);?$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SoftwareCredit();

    [GeneratedRegex(@"://|@|\b[a-z0-9-]+\.(?:com|net|org|co\.uk)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WebAddress();
}
