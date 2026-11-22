namespace Opdsy.Server.Admin.Dictionaries;

public sealed record CataloguePack(
    string Id,
    string Language,
    string Name,
    string Version,
    string Source,
    string Licence,
    Uri Url,
    string Sha256,
    long Bytes);

public sealed class DictionaryCatalogue
{
    public const string PackOrigin = "https://www.binarymeadow.com/dictionaries/";

    public DictionaryCatalogue()
        : this([
            new CataloguePack(
                "en",
                "en",
                "English",
                "2025.1",
                "Open English WordNet 2025",
                "CC BY 4.0",
                new Uri(PackOrigin + "opdsy-dict-en-2025.1.zip"),
                "8636fe9998fefe2ff772f2012f0b79acc72155ce3c5e7a6d980f25b680bf1e2a",
                7525401),
        ])
    {
    }

    public DictionaryCatalogue(IReadOnlyList<CataloguePack> packs)
    {
        ArgumentNullException.ThrowIfNull(packs);
        if (packs.Any(pack => !IsAllowed(pack.Url)))
        {
            throw new ArgumentException("Dictionary packs must be served from the pinned origin.", nameof(packs));
        }

        Packs = packs;
    }

    public IReadOnlyList<CataloguePack> Packs { get; }

    public CataloguePack? Find(string id) => Packs.FirstOrDefault(pack => string.Equals(pack.Id, id, StringComparison.Ordinal));

    public static bool IsAllowed(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return url.IsAbsoluteUri && url.Scheme == Uri.UriSchemeHttps && url.AbsoluteUri.StartsWith(PackOrigin, StringComparison.Ordinal);
    }
}
