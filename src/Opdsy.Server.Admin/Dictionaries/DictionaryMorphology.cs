using System.Text.RegularExpressions;

namespace Opdsy.Server.Admin.Dictionaries;

public static partial class DictionaryMorphology
{
    public const int MaxSelection = 120;

    private static readonly (string Suffix, string Replacement)[] Detachment =
    [
        ("ches", "ch"), ("shes", "sh"), ("sses", "ss"), ("xes", "x"), ("zes", "z"), ("men", "man"),
        ("ies", "y"), ("ves", "f"), ("ves", "fe"), ("ing", string.Empty), ("ing", "e"), ("ied", "y"),
        ("ed", string.Empty), ("ed", "e"), ("iest", "y"), ("est", string.Empty), ("est", "e"), ("ier", "y"),
        ("er", string.Empty), ("er", "e"), ("es", string.Empty), ("es", "e"), ("s", string.Empty),
    ];

    public static string PackKey(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return Invisible().Replace(word, string.Empty).Replace('’', '\'').Replace('‘', '\'').ToLowerInvariant().Trim();
    }

    public static string? CleanWord(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxSelection)
        {
            return null;
        }

        var word = EdgePunctuation().Replace(Invisible().Replace(value, string.Empty).Trim(), string.Empty);
        return WordLike().IsMatch(word) ? word : null;
    }

    public static string? CleanPhrase(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxSelection)
        {
            return null;
        }

        var words = EdgePunctuation().Replace(Invisible().Replace(value, string.Empty).Trim(), string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length is >= 2 and <= 4 && words.All(WordLike().IsMatch) ? string.Join(' ', words) : null;
    }

    public static IReadOnlyList<string> LemmaCandidates(string word)
    {
        var key = PackKey(word);
        var output = new List<string>();
        if (key.Length == 0)
        {
            return output;
        }

        output.Add(key);
        void Push(string candidate)
        {
            if (candidate.Length >= 2 && !output.Contains(candidate))
            {
                output.Add(candidate);
            }
        }

        if (key.EndsWith("'s", StringComparison.Ordinal))
        {
            Push(key[..^2]);
        }

        if (key.EndsWith("s'", StringComparison.Ordinal))
        {
            Push(key[..^1]);
        }

        foreach (var (suffix, replacement) in Detachment)
        {
            if (!key.EndsWith(suffix, StringComparison.Ordinal) || key.Length - suffix.Length < 2)
            {
                continue;
            }

            var stem = key[..^suffix.Length];
            Push(stem + replacement);
            if (replacement.Length == 0 && Undouble(stem) is { } undoubled)
            {
                Push(undoubled);
            }
        }

        if (key.Contains('-', StringComparison.Ordinal))
        {
            var parts = key.Split('-', StringSplitOptions.RemoveEmptyEntries);
            Push(string.Concat(parts));
            if (parts.Length > 0)
            {
                Push(parts[^1]);
            }
        }

        return output;
    }

    private static string? Undouble(string stem)
    {
        if (stem.Length < 3)
        {
            return null;
        }

        var last = stem[^1];
        return last == stem[^2] && "bdfglmnprt".Contains(last, StringComparison.Ordinal) ? stem[..^1] : null;
    }

    [GeneratedRegex("[\u00AD\u200B\u200C\u200D\uFEFF]")]
    private static partial Regex Invisible();

    [GeneratedRegex("^[\\s\"'“”‘’«»(){}\\[\\]<>.,;:!?¿¡…\u2014\u2013-]+|[\\s\"'“”‘’«»(){}\\[\\]<>.,;:!?¿¡…\u2014\u2013-]+$")]
    private static partial Regex EdgePunctuation();

    [GeneratedRegex("^\\p{L}[\\p{L}\\p{M}'’-]*$")]
    private static partial Regex WordLike();
}
