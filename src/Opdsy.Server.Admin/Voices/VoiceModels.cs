namespace Opdsy.Server.Admin.Voices;

public sealed record VoiceStatus(IReadOnlyList<VoicePackStatus> Packs, string? DefaultVoice, VoicePackProgress? Progress);

public sealed record VoicePackStatus(string Id, long Bytes, bool Installed, IReadOnlyList<VoiceEntryStatus> Voices);

public sealed record VoiceEntryStatus(string Id, string? Name, string Gender, string? Accent, long Bytes, bool Installed);

public sealed record VoicePackProgress(string PackId, string State, long Received, long Total, string? Error);

public sealed record SpeechRequest(string? Text, string? Voice);

public sealed record DefaultVoiceRequest(string? Voice);

public enum VoicePackStartResult
{
    Started,
    UnknownPack,
    Busy,
}

public enum VoiceRemoveResult
{
    Removed,
    NotInstalled,
    Busy,
}

public enum VoiceInstallResult
{
    Installed,
    UnknownVoice,
    PackMissing,
    DownloadFailed,
    Invalid,
}

internal sealed class PocketManifest
{
    public int Format { get; set; }

    public string LanguageTag { get; set; } = string.Empty;

    public string Precision { get; set; } = string.Empty;

    public double Temperature { get; set; }

    public int LsdSteps { get; set; }

    public int Threads { get; set; }
}
