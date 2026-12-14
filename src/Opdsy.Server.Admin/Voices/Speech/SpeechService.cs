using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;

namespace Opdsy.Server.Admin.Voices.Speech;

public enum SpeechOutcome
{
    Spoken,
    NoVoice,
    UnknownVoice,
    Busy,
    Failed,
}

public sealed record SpeechAudio(SpeechOutcome Outcome, byte[]? Wav = null);

public sealed record ReaderVoice(string Key, string Pack, string Id, string? Name, string Gender, string? Accent);

public sealed record ReaderVoices(IReadOnlyList<ReaderVoice> Voices, string? DefaultVoice);

public sealed partial class SpeechService(VoiceService voices, ILogger<SpeechService> logger) : IDisposable
{
    public const int MaxTextLength = 1000;
    private static readonly TimeSpan QueueWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan IdleUnload = TimeSpan.FromMinutes(10);
    private const int CachedClips = 32;
    private const long CachedBytes = 16 * 1024 * 1024;

    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly SpeechCache cache = new(CachedClips, CachedBytes);
    private PocketEngine? engine;
    private string? enginePack;
    private Timer? idle;

    public async Task<ReaderVoices> VoicesAsync(CancellationToken cancellationToken)
    {
        var list = voices.InstalledVoices()
            .OrderBy(entry => entry.Voice.Name is null)
            .Select(entry => new ReaderVoice(VoiceService.Key(entry.Pack, entry.Voice), entry.Pack.Id, entry.Voice.Id, entry.Voice.Name, entry.Voice.Gender, entry.Voice.Accent))
            .ToList();
        return new ReaderVoices(list, await voices.DefaultVoiceAsync(cancellationToken));
    }

    public async Task<SpeechAudio> SpeakAsync(string text, string? voice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        var key = string.IsNullOrEmpty(voice) ? await voices.DefaultVoiceAsync(cancellationToken) : voice;
        if (key is null)
        {
            return new SpeechAudio(SpeechOutcome.NoVoice);
        }

        if (voices.Resolve(key) is not { } chosen || !voices.PackInstalled(chosen.Pack.Id) || !voices.VoiceInstalled(chosen.Pack.Id, chosen.Voice.Id))
        {
            return new SpeechAudio(SpeechOutcome.UnknownVoice);
        }

        if (cache.Get(chosen.Pack.Id, key, text) is { } remembered)
        {
            return new SpeechAudio(SpeechOutcome.Spoken, remembered);
        }

        if (!await gate.WaitAsync(QueueWait, cancellationToken))
        {
            return new SpeechAudio(SpeechOutcome.Busy);
        }

        try
        {
            var path = voices.VoicePath(chosen.Pack.Id, chosen.Voice.Id);
            var samples = await Task.Run(() => EngineFor(chosen.Pack.Id).Synthesise(text, key, path, cancellationToken), cancellationToken);
            var wav = WaveFile.WritePcm16(CollectionsMarshal.AsSpan(samples), PocketEngine.SampleRate);
            cache.Add(chosen.Pack.Id, key, text, wav);
            return new SpeechAudio(SpeechOutcome.Spoken, wav);
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or IOException or InvalidDataException)
        {
            LogSpeechFailed(logger, ex, chosen.Pack.Id);
            Release();
            return new SpeechAudio(SpeechOutcome.Failed);
        }
        finally
        {
            ScheduleUnload();
            gate.Release();
        }
    }

    public async Task UnloadAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            Release();
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose()
    {
        idle?.Dispose();
        Release();
        gate.Dispose();
    }

    private void Release()
    {
        Unload();
        cache.Clear();
    }

    // Environment.ProcessorCount respects container CPU limits, and more threads than cores starves the engine.
    internal static int EngineThreads(int processors) => Math.Clamp(processors, 1, 4);

    private PocketEngine EngineFor(string packId)
    {
        if (engine is not null && enginePack == packId)
        {
            return engine;
        }

        Unload();
        var directory = voices.PackDirectory(packId);
        var manifest = VoicePackArchive.ReadManifest(directory) ?? throw new InvalidDataException("The voice pack manifest is missing.");
        var threads = EngineThreads(Environment.ProcessorCount);
        engine = new PocketEngine(directory, manifest, threads);
        enginePack = packId;
        LogEngineLoaded(logger, packId, threads);
        return engine;
    }

    private void Unload()
    {
        engine?.Dispose();
        engine = null;
        enginePack = null;
    }

    private void ScheduleUnload()
    {
        idle ??= new Timer(_ =>
        {
            if (gate.Wait(0))
            {
                try
                {
                    Release();
                }
                finally
                {
                    gate.Release();
                }
            }
        });
        idle.Change(IdleUnload, Timeout.InfiniteTimeSpan);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Loaded the {Pack} speech engine with {Threads} threads")]
    private static partial void LogEngineLoaded(ILogger logger, string pack, int threads);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Speech synthesis with the {Pack} voice pack failed")]
    private static partial void LogSpeechFailed(ILogger logger, Exception exception, string pack);
}
