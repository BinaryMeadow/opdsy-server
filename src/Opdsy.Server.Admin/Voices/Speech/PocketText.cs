using System.Text;

namespace Opdsy.Server.Admin.Voices.Speech;

internal sealed record SpeechChunk(string Text, bool SentenceEnd);

internal static class PocketText
{
    private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "mr", "mrs", "ms", "dr", "st", "jr", "sr", "vs", "etc", "inc", "ltd", "prof",
        "gen", "gov", "sgt", "cpl", "pvt", "capt", "lt", "col",
    };

    private static readonly char[] Whitespace = [' ', '\t', '\n', '\r'];

    public static IReadOnlyList<SpeechChunk> Chunk(string text, Func<string, int> tokens, int maxTokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var sentences = SplitSentences(text);
        if (sentences.Count == 0)
        {
            sentences.Add(text);
        }

        var result = new List<SpeechChunk>();
        foreach (var sentence in sentences)
        {
            var parts = tokens(sentence.Trim(Whitespace)) <= maxTokens ? [sentence] : SplitOversized(sentence, tokens, maxTokens);
            for (var i = 0; i < parts.Count; i++)
            {
                result.Add(new SpeechChunk(parts[i], i == parts.Count - 1));
            }
        }

        return result;
    }

    public static (string Text, int EosExtra) Prepare(string raw)
    {
        var text = new StringBuilder(raw.Length);
        foreach (var c in raw)
        {
            if (c is not ('"' or '`' or '\u201C' or '\u201D'))
            {
                text.Append(c is '\n' or '\r' ? ' ' : c);
            }
        }

        var trimmed = text.ToString().Trim('\'', '`', '\u2018', '\u2019').Trim(Whitespace);
        if (trimmed.Length == 0)
        {
            return (string.Empty, 3);
        }

        var words = trimmed.Split(Whitespace, StringSplitOptions.RemoveEmptyEntries).Length;
        var eosExtra = words <= 4 ? 5 : 3;
        if (char.IsLower(trimmed[0]))
        {
            trimmed = char.ToUpperInvariant(trimmed[0]) + trimmed[1..];
        }

        if (char.IsLetterOrDigit(trimmed[^1]))
        {
            trimmed += ".";
        }

        return (words < 5 ? "        " + trimmed : trimmed, eosExtra);
    }

    internal static List<string> SplitSentences(string text)
    {
        var sentences = new List<string>();
        var current = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            current.Append(c);
            if (c is not ('.' or '!' or '?') || (c == '.' && (Ellipsis(text, i) || IsAbbreviation(text, i))))
            {
                continue;
            }

            if (i + 1 >= text.Length || text[i + 1] is ' ' or '"' or '\'' or '\n' or '\u201D' or '\u2019')
            {
                Add(sentences, current.ToString());
                current.Clear();
            }
        }

        Add(sentences, current.ToString());
        return sentences;
    }

    private static bool Ellipsis(string text, int i) => (i + 1 < text.Length && text[i + 1] == '.') || (i > 0 && text[i - 1] == '.');

    private static bool IsAbbreviation(string text, int dot)
    {
        if (dot < 2)
        {
            return false;
        }

        var start = dot;
        while (start > 0 && char.IsLetter(text[start - 1]))
        {
            start--;
        }

        return Abbreviations.Contains(text[start..dot]);
    }

    private static void Add(List<string> list, string value)
    {
        var trimmed = value.TrimStart(Whitespace);
        if (trimmed.Trim(Whitespace).Length > 0)
        {
            list.Add(trimmed);
        }
    }

    private static List<string> SplitOversized(string sentence, Func<string, int> tokens, int maxTokens)
    {
        var clauses = new List<string>();
        var current = new StringBuilder();
        foreach (var c in sentence)
        {
            current.Append(c);
            if (c is ',' or ';' or ':')
            {
                AddTrimmed(clauses, current.ToString());
                current.Clear();
            }
        }

        AddTrimmed(clauses, current.ToString());
        var units = new List<string>();
        foreach (var clause in clauses)
        {
            if (tokens(clause) <= maxTokens)
            {
                units.Add(clause);
                continue;
            }

            units.AddRange(Pack(clause.Split(Whitespace, StringSplitOptions.RemoveEmptyEntries), tokens, maxTokens));
        }

        return Pack(units, tokens, maxTokens);
    }

    private static List<string> Pack(IEnumerable<string> units, Func<string, int> tokens, int maxTokens)
    {
        var chunks = new List<string>();
        var part = string.Empty;
        foreach (var unit in units)
        {
            var candidate = part.Length == 0 ? unit : part + " " + unit;
            if (part.Length > 0 && tokens(candidate) > maxTokens)
            {
                chunks.Add(part);
                part = unit;
            }
            else
            {
                part = candidate;
            }
        }

        if (part.Length > 0)
        {
            chunks.Add(part);
        }

        return chunks;
    }

    private static void AddTrimmed(List<string> list, string value)
    {
        var trimmed = value.Trim(Whitespace);
        if (trimmed.Length > 0)
        {
            list.Add(trimmed);
        }
    }
}
