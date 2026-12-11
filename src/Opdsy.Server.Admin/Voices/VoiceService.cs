using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Admin.Settings;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Library.Configuration;

namespace Opdsy.Server.Admin.Voices;

public sealed partial class VoiceService(
    IOptions<LibraryOptions> options,
    IHttpClientFactory httpClients,
    VoiceCatalogue catalogue,
    AdminSettingsStore settings,
    IAuditLog audit,
    ILogger<VoiceService> logger) : IDisposable
{
    public const string HttpClientName = "Opdsy.Voices";
    public const string DirectoryName = "voices";
    public const string DefaultVoiceKey = "reader.default-voice";
    public const string StateDownloading = "downloading";
    public const string StateExtracting = "extracting";
    public const string StateFailed = "failed";
    private const string SpeakersDirectory = "speakers";

    private readonly SemaphoreSlim packGate = new(1, 1);
    private readonly CancellationTokenSource stopping = new();
    private readonly Lock progressGate = new();
    private VoicePackProgress? progress;
    private Task? running;

    public string Root => Path.Join(options.Value.ConfigDirectory, DirectoryName);

    public string PackDirectory(string packId) => Path.Join(Root, packId);

    public string VoicePath(string packId, string voiceId) => Path.Join(Root, SpeakersDirectory, packId, voiceId + ".wav");

    public bool PackInstalled(string packId) => VoicePackArchive.IsInstalled(PackDirectory(packId));

    public bool VoiceInstalled(string packId, string voiceId) => File.Exists(VoicePath(packId, voiceId));

    public void Dispose()
    {
        stopping.Cancel();
        try
        {
            running?.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // Dispose only waits for the cancelled install to stop; its outcome no longer matters.
        }

        stopping.Dispose();
        packGate.Dispose();
    }

    public async Task<VoiceStatus> StatusAsync(CancellationToken cancellationToken)
    {
        var packs = catalogue.Packs.Select(pack => new VoicePackStatus(
            pack.Id,
            pack.Bytes,
            PackInstalled(pack.Id),
            pack.Voices.Select(v => new VoiceEntryStatus(v.Id, v.Name, v.Gender, v.Accent, v.Bytes, VoiceInstalled(pack.Id, v.Id))).ToList())).ToList();
        return new VoiceStatus(packs, await DefaultVoiceAsync(cancellationToken), CurrentProgress());
    }

    public IEnumerable<(CatalogueVoicePack Pack, CatalogueVoice Voice)> InstalledVoices() =>
        catalogue.Packs.Where(pack => PackInstalled(pack.Id))
            .SelectMany(pack => pack.Voices.Where(voice => VoiceInstalled(pack.Id, voice.Id)).Select(voice => (pack, voice)));

    public async Task<string?> DefaultVoiceAsync(CancellationToken cancellationToken)
    {
        var stored = await settings.GetStringAsync(DefaultVoiceKey, cancellationToken);
        if (stored is not null && Resolve(stored) is { } chosen && PackInstalled(chosen.Pack.Id) && VoiceInstalled(chosen.Pack.Id, chosen.Voice.Id))
        {
            return stored;
        }

        return InstalledVoices().OrderBy(entry => entry.Voice.Name is null).Select(entry => Key(entry.Pack, entry.Voice)).FirstOrDefault();
    }

    public async Task<bool> SetDefaultVoiceAsync(string? key, CancellationToken cancellationToken)
    {
        if (key is not null && (Resolve(key) is not { } chosen || !VoiceInstalled(chosen.Pack.Id, chosen.Voice.Id)))
        {
            return false;
        }

        await settings.SetStringAsync(DefaultVoiceKey, key, cancellationToken);
        return true;
    }

    public (CatalogueVoicePack Pack, CatalogueVoice Voice)? Resolve(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var parts = key.Split('/');
        return parts.Length == 2 && catalogue.Find(parts[0]) is { } pack && catalogue.FindVoice(parts[0], parts[1]) is { } voice ? (pack, voice) : null;
    }

    public static string Key(CatalogueVoicePack pack, CatalogueVoice voice)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(voice);
        return pack.Id + "/" + voice.Id;
    }

    public VoicePackStartResult StartPackInstall(string packId, AuditActor actor)
    {
        if (catalogue.Find(packId) is not { } pack)
        {
            return VoicePackStartResult.UnknownPack;
        }

        if (!packGate.Wait(0))
        {
            return VoicePackStartResult.Busy;
        }

        SetProgress(new VoicePackProgress(pack.Id, StateDownloading, 0, pack.Bytes, null));
        running = Task.Run(() => InstallPackAsync(pack, actor, stopping.Token));
        return VoicePackStartResult.Started;
    }

    public async Task<VoiceRemoveResult> RemovePackAsync(string packId, CancellationToken cancellationToken)
    {
        if (catalogue.Find(packId) is null)
        {
            return VoiceRemoveResult.NotInstalled;
        }

        if (!await packGate.WaitAsync(0, cancellationToken))
        {
            return VoiceRemoveResult.Busy;
        }

        try
        {
            ClearFailure(packId);
            var speakers = Path.Join(Root, SpeakersDirectory, packId);
            if (Directory.Exists(speakers))
            {
                Directory.Delete(speakers, recursive: true);
            }

            if (!Directory.Exists(PackDirectory(packId)))
            {
                return VoiceRemoveResult.NotInstalled;
            }

            Directory.Delete(PackDirectory(packId), recursive: true);
            return VoiceRemoveResult.Removed;
        }
        finally
        {
            packGate.Release();
        }
    }

    public async Task<VoiceInstallResult> InstallVoiceAsync(string packId, string voiceId, CancellationToken cancellationToken)
    {
        if (catalogue.FindVoice(packId, voiceId) is not { } voice)
        {
            return VoiceInstallResult.UnknownVoice;
        }

        if (!PackInstalled(packId))
        {
            return VoiceInstallResult.PackMissing;
        }

        var target = VoicePath(packId, voiceId);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            using var client = httpClients.CreateClient(HttpClientName);
            if (!await VoiceDownloader.DownloadAsync(client, VoiceCatalogue.VoiceUrl(voice), temporary, voice.Bytes, voice.Sha256, null, cancellationToken))
            {
                LogVoiceInvalid(logger, packId, voiceId);
                return VoiceInstallResult.Invalid;
            }

            File.Move(temporary, target, overwrite: true);
            return VoiceInstallResult.Installed;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogVoiceDownloadFailed(logger, ex, packId, voiceId);
            return VoiceInstallResult.DownloadFailed;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public bool RemoveVoice(string packId, string voiceId)
    {
        if (catalogue.FindVoice(packId, voiceId) is null || !VoiceInstalled(packId, voiceId))
        {
            return false;
        }

        File.Delete(VoicePath(packId, voiceId));
        return true;
    }

    private async Task InstallPackAsync(CatalogueVoicePack pack, AuditActor actor, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Root);
        var suffix = Guid.NewGuid().ToString("N");
        var archive = Path.Join(Root, "." + pack.Id + "-" + suffix + ".zip");
        var staging = Path.Join(Root, "." + pack.Id + "-" + suffix);
        try
        {
            using var client = httpClients.CreateClient(HttpClientName);
            var downloaded = await VoiceDownloader.DownloadAsync(
                client, VoiceCatalogue.PackUrl(pack), archive, pack.Bytes, pack.Sha256,
                received => SetProgress(new VoicePackProgress(pack.Id, StateDownloading, received, pack.Bytes, null)),
                cancellationToken);
            if (!downloaded)
            {
                Fail(pack.Id, "The download did not match its pinned size and checksum.");
                return;
            }

            SetProgress(new VoicePackProgress(pack.Id, StateExtracting, pack.Bytes, pack.Bytes, null));
            if (!await VoicePackArchive.ExtractAsync(archive, staging, cancellationToken))
            {
                Fail(pack.Id, "The voice pack archive is not valid.");
                return;
            }

            Replace(staging, PackDirectory(pack.Id));
            SetProgress(null);
            LogPackInstalled(logger, pack.Id);
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.VoicePackInstalled, actor, $"Installed the {pack.Id} voice pack."), CancellationToken.None);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException or JsonException or TaskCanceledException)
        {
            LogPackFailed(logger, ex, pack.Id);
            Fail(pack.Id, cancellationToken.IsCancellationRequested ? "The server stopped before the download finished." : "The voice pack could not be downloaded or saved. Check the server can reach github.com and has enough free disk space.");
        }
        finally
        {
            File.Delete(archive);
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }

            packGate.Release();
        }
    }

    private static void Replace(string staging, string target)
    {
        if (Directory.Exists(target))
        {
            Directory.Delete(target, recursive: true);
        }

        Directory.Move(staging, target);
    }

    private VoicePackProgress? CurrentProgress()
    {
        lock (progressGate)
        {
            return progress;
        }
    }

    private void SetProgress(VoicePackProgress? value)
    {
        lock (progressGate)
        {
            progress = value;
        }
    }

    private void Fail(string packId, string error) => SetProgress(new VoicePackProgress(packId, StateFailed, 0, 0, error));

    private void ClearFailure(string packId)
    {
        lock (progressGate)
        {
            if (progress is { State: StateFailed } failed && failed.PackId == packId)
            {
                progress = null;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Installed the {Pack} voice pack")]
    private static partial void LogPackInstalled(ILogger logger, string pack);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Pack} voice pack could not be installed")]
    private static partial void LogPackFailed(ILogger logger, Exception exception, string pack);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Pack}/{Voice} voice did not match its pinned size and checksum")]
    private static partial void LogVoiceInvalid(ILogger logger, string pack, string voice);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Pack}/{Voice} voice could not be downloaded")]
    private static partial void LogVoiceDownloadFailed(ILogger logger, Exception exception, string pack, string voice);
}
