using System.Text.Json;
using System.Text.RegularExpressions;

namespace Opdsy.Server.Admin.Voices;

public sealed record CatalogueVoice(string Id, string? Name, string Gender, string? Accent, string Sha256, long Bytes);

public sealed record CatalogueVoicePack(string Id, string File, string Sha256, long Bytes, IReadOnlyList<CatalogueVoice> Voices);

public sealed partial class VoiceCatalogue
{
    public const string PackOrigin = "https://github.com/BinaryMeadow/opdsy-voices/releases/download/models-v1/";
    public const string VoiceOrigin = "https://github.com/BinaryMeadow/opdsy-voices/releases/download/voices-v1/";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string ResourceName = "Opdsy.Server.Admin.Voices.voice-catalogue.json";

    public VoiceCatalogue()
        : this(LoadEmbedded())
    {
    }

    public VoiceCatalogue(IReadOnlyList<CatalogueVoicePack> packs)
    {
        ArgumentNullException.ThrowIfNull(packs);
        var valid = packs.All(pack =>
            SafeId().IsMatch(pack.Id)
            && SafeFile().IsMatch(pack.File)
            && Sha256Hex().IsMatch(pack.Sha256)
            && pack.Voices.All(voice => SafeId().IsMatch(voice.Id) && Sha256Hex().IsMatch(voice.Sha256)));
        if (!valid)
        {
            throw new ArgumentException("The voice catalogue contains an invalid entry.", nameof(packs));
        }

        Packs = packs;
    }

    public IReadOnlyList<CatalogueVoicePack> Packs { get; }

    public CatalogueVoicePack? Find(string id) => Packs.FirstOrDefault(pack => string.Equals(pack.Id, id, StringComparison.Ordinal));

    public CatalogueVoice? FindVoice(string packId, string voiceId) =>
        Find(packId)?.Voices.FirstOrDefault(voice => string.Equals(voice.Id, voiceId, StringComparison.Ordinal));

    public static Uri PackUrl(CatalogueVoicePack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        return new Uri(PackOrigin + pack.File);
    }

    public static Uri VoiceUrl(CatalogueVoice voice)
    {
        ArgumentNullException.ThrowIfNull(voice);
        return new Uri(VoiceOrigin + voice.Id + ".wav");
    }

    private static List<CatalogueVoicePack> LoadEmbedded()
    {
        using var stream = typeof(VoiceCatalogue).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The voice catalogue resource is missing.");
        var document = JsonSerializer.Deserialize<CatalogueDocument>(stream, Json)
            ?? throw new InvalidOperationException("The voice catalogue resource is empty.");
        return document.Packs;
    }

    [GeneratedRegex("^[a-z0-9-]{1,40}$")]
    private static partial Regex SafeId();

    [GeneratedRegex("^[A-Za-z0-9._-]{1,80}$")]
    private static partial Regex SafeFile();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256Hex();

    private sealed class CatalogueDocument
    {
        public List<CatalogueVoicePack> Packs { get; set; } = [];
    }
}
