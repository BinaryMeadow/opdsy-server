namespace Opdsy.Server.Metadata.Online;

public static class LanguageMatch
{
    public const int MinimumHits = 3;

    private static readonly Dictionary<string, HashSet<string>> Words = new(StringComparer.Ordinal)
    {
        ["en"] = Set("the", "and", "of", "to", "is", "that", "with", "his", "her", "for", "was", "from", "who", "this", "they"),
        ["fr"] = Set("le", "les", "des", "et", "est", "une", "dans", "qui", "du", "pour", "sur", "pas", "avec", "son", "au"),
        ["de"] = Set("der", "die", "das", "und", "ist", "ein", "eine", "nicht", "mit", "von", "zu", "den", "sich", "auf", "dem"),
        ["es"] = Set("el", "los", "las", "y", "es", "del", "con", "por", "para", "su", "como", "pero", "al", "sus", "una"),
        ["it"] = Set("il", "gli", "della", "che", "di", "per", "non", "sono", "nel", "alla", "suo", "anche", "delle", "questo", "dei"),
        ["pt"] = Set("os", "um", "do", "da", "nao", "em", "seu", "sua", "uma", "mais", "ao", "dos", "foi", "pelo", "pela"),
        ["nl"] = Set("het", "een", "van", "dat", "niet", "zijn", "voor", "ook", "maar", "hij", "wordt", "naar", "deze", "bij", "werd"),
    };

    public static string? Primary(string? code)
    {
        var value = ProviderValues.Language(code);
        return value?.Split('-', '_')[0].ToLowerInvariant();
    }

    public static string? Guess(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var tokens = TextSimilarity.Normalise(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var counts = Words.Select(w => (Language: w.Key, Hits: tokens.Count(w.Value.Contains))).OrderByDescending(c => c.Hits).ToList();
        var best = counts[0];
        var next = counts[1].Hits;
        return best.Hits >= MinimumHits && best.Hits >= next * 1.5 ? best.Language : null;
    }

    public static bool? Matches(string? expected, MetadataCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var wanted = Primary(expected);
        if (wanted is null)
        {
            return null;
        }

        var actual = Primary(candidate.Language) ?? Guess(candidate.Description);
        return actual is null ? null : actual == wanted;
    }

    public static string? Prefer(IEnumerable<string> codes, string? preferred)
    {
        ArgumentNullException.ThrowIfNull(codes);
        var languages = codes.Select(ProviderValues.Language).OfType<string>().ToList();
        var wanted = Primary(preferred);
        return languages.Find(l => Primary(l) == wanted) ?? languages.FirstOrDefault();
    }

    private static HashSet<string> Set(params string[] words) => new(words, StringComparer.Ordinal);
}
