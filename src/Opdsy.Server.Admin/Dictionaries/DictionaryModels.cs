using System.Text.Json.Serialization;

namespace Opdsy.Server.Admin.Dictionaries;

public sealed record DictionaryPackStatus(
    string Id,
    string Language,
    string Name,
    string Version,
    string Source,
    string Licence,
    long Bytes,
    bool Installed,
    string? InstalledVersion,
    string? Attribution,
    int? EntryCount);

public sealed record InstalledPack(string Id, string Language, string Name, string Source, string Licence, string Attribution);

public sealed record DefinitionSense(string PartOfSpeech, string Gloss, string? Example, IReadOnlyList<string>? Synonyms);

public sealed record Definition(string Word, string? Queried, string? Pronunciation, IReadOnlyList<DefinitionSense> Senses, string PackId);

public enum DictionaryInstallResult
{
    Installed,
    UnknownPack,
    Busy,
    DownloadFailed,
    Invalid,
}

internal sealed class PackManifest
{
    public int FormatVersion { get; set; }

    public string Id { get; set; } = string.Empty;

    public string Language { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public string Source { get; set; } = string.Empty;

    public string Licence { get; set; } = string.Empty;

    public string Attribution { get; set; } = string.Empty;

    public int EntryCount { get; set; }

    public List<PackShard> Shards { get; set; } = [];
}

internal sealed class PackShard
{
    public string File { get; set; } = string.Empty;

    public string FirstKey { get; set; } = string.Empty;

    public string LastKey { get; set; } = string.Empty;

    public long Bytes { get; set; }

    public string Sha256 { get; set; } = string.Empty;
}

internal sealed class PackRecord
{
    [JsonPropertyName("w")]
    public string? Word { get; set; }

    [JsonPropertyName("i")]
    public string? Pronunciation { get; set; }

    [JsonPropertyName("s")]
    public List<PackSense>? Senses { get; set; }

    [JsonPropertyName("r")]
    public string? Redirect { get; set; }
}

internal sealed class PackSense
{
    [JsonPropertyName("p")]
    public string PartOfSpeech { get; set; } = string.Empty;

    [JsonPropertyName("g")]
    public string Gloss { get; set; } = string.Empty;

    [JsonPropertyName("x")]
    public string? Example { get; set; }

    [JsonPropertyName("y")]
    public List<string>? Synonyms { get; set; }
}
