using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.Tokenizers;

namespace Opdsy.Server.Admin.Voices.Speech;

internal sealed class PocketEngine : IDisposable
{
    public const int SampleRate = 24000;
    private const int MaxTextTokens = 50;
    private const int MaxFrames = 500;
    private const int MaxVoiceSamples = 30 * SampleRate;
    private const int FirstBatch = 1;
    private const int MaxBatch = 15;
    private const int LatentSize = 32;
    private const int EmbeddingSize = 1024;
    private const int SentencePauseSamples = SampleRate / 4;
    private static readonly float[] SentencePause = new float[SentencePauseSamples];
    private const float EosThreshold = -4f;
    private const int CachedVoices = 3;

    private readonly SessionOptions _options;
    private readonly RunOptions _run = new();
    private readonly RunOptions _decodeRun = new();
    private readonly InferenceSession _encoder;
    private readonly InferenceSession _text;
    private readonly InferenceSession _flow;
    private readonly StatefulModel _main;
    private readonly StatefulModel _decoder;
    private readonly InferenceSession _mainSession;
    private readonly InferenceSession _decoderSession;
    private readonly SentencePieceTokenizer _tokenizer;
    private readonly float _noise;
    private readonly int _steps;
    private readonly LinkedList<(string Key, OrtValue[] State)> _voices = new();
    private readonly Xoshiro _random = new();

    public PocketEngine(string directory, PocketManifest manifest, int threads)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        _options = new SessionOptions
        {
            IntraOpNumThreads = threads,
            InterOpNumThreads = 1,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            EnableCpuMemArena = false,
            EnableMemoryPattern = false,
        };

        // Idle ONNX threads would otherwise spin, taking CPU from the main and decoder sessions running side by side.
        _options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        var models = Path.Join(directory, "models");
        _encoder = new InferenceSession(Path.Join(models, "mimi_encoder.onnx"), _options);
        _text = new InferenceSession(Path.Join(models, "text_conditioner.onnx"), _options);
        _flow = new InferenceSession(Path.Join(models, "flow_lm_flow.onnx"), _options);
        _mainSession = new InferenceSession(Path.Join(models, "flow_lm_main.onnx"), _options);
        _decoderSession = new InferenceSession(Path.Join(models, "mimi_decoder.onnx"), _options);
        _main = new StatefulModel(_mainSession);
        _decoder = new StatefulModel(_decoderSession);
        using (var stream = File.OpenRead(Path.Join(models, "tokenizer.model")))
        {
            _tokenizer = SentencePieceTokenizer.Create(stream, addBeginningOfSentence: false, addEndOfSentence: false);
        }

        _noise = (float)Math.Sqrt(manifest.Temperature);
        _steps = manifest.LsdSteps;
    }

    public List<float> Synthesise(string text, string voiceKey, string voicePath, CancellationToken cancellationToken)
    {
        var voice = VoiceState(voiceKey, voicePath);
        var samples = new List<float>(SampleRate * 4);
        foreach (var chunk in PocketText.Chunk(text, Tokens, MaxTextTokens))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (prepared, eosExtra) = PocketText.Prepare(chunk.Text);
            if (prepared.Length == 0)
            {
                continue;
            }

            var ids = _tokenizer.EncodeToIds(prepared);
            var frames = Math.Min(MaxFrames, Math.Max(1, (int)Math.Ceiling(((ids.Count / 3.0) + 2.0) * 12.5)));
            Generate(ids, voice, frames, eosExtra, samples, cancellationToken);
            if (chunk.SentenceEnd)
            {
                samples.AddRange(SentencePause);
            }
        }

        return samples;
    }

    public void Dispose()
    {
        foreach (var (_, state) in _voices)
        {
            _main.Release(state);
        }

        _main.Dispose();
        _decoder.Dispose();
        _mainSession.Dispose();
        _decoderSession.Dispose();
        _encoder.Dispose();
        _text.Dispose();
        _flow.Dispose();
        _run.Dispose();
        _decodeRun.Dispose();
        _options.Dispose();
    }

    private int Tokens(string text) => text.Length == 0 ? 0 : _tokenizer.EncodeToIds(text).Count;

    private OrtValue[] VoiceState(string key, string path)
    {
        for (var node = _voices.First; node is not null; node = node.Next)
        {
            if (node.Value.Key == key)
            {
                _voices.Remove(node);
                _voices.AddFirst(node);
                return node.Value.State;
            }
        }

        var audio = WaveFile.ReadMono(File.ReadAllBytes(path), SampleRate);
        if (audio.Length > MaxVoiceSamples)
        {
            Array.Resize(ref audio, MaxVoiceSamples);
        }

        using var input = OrtValue.CreateTensorValueFromMemory(audio, [1, 1, audio.Length]);
        using var encoded = _encoder.Run(_run, ["audio"], [input], ["conditioning"]);
        _main.Reset();
        Condition(encoded[0]);
        var state = _main.Snapshot();
        _voices.AddFirst((key, state));
        if (_voices.Count > CachedVoices)
        {
            _main.Release(_voices.Last!.Value.State);
            _voices.RemoveLast();
        }

        return state;
    }

    private void Condition(OrtValue embeddings)
    {
        using var sequence = OrtValue.CreateTensorValueFromMemory(Array.Empty<float>(), [1, 0, LatentSize]);
        foreach (var output in _main.Run(_run, new Dictionary<string, OrtValue> { ["sequence"] = sequence, ["text_embeddings"] = embeddings }).Values)
        {
            output.Dispose();
        }
    }

    private void Generate(IReadOnlyList<int> ids, OrtValue[] voice, int maxFrames, int eosExtra, List<float> samples, CancellationToken cancellationToken)
    {
        long[] tokens = [.. ids.Select(id => (long)id)];
        using (var tokenValue = OrtValue.CreateTensorValueFromMemory(tokens, [1, tokens.Length]))
        using (var embedded = _text.Run(_run, ["token_ids"], [tokenValue], ["embeddings"]))
        {
            _main.Restore(voice);
            Condition(embedded[0]);
        }

        // The decoder runs on its own thread while the next frames are generated, as the mobile engine does.
        _decoder.Reset();
        using var pipeline = new DecodePipeline<float[]>(latents => Decode(latents, samples));
        var previous = Enumerable.Repeat(float.NaN, LatentSize).ToArray();
        var batch = new List<float[]>(MaxBatch);
        var first = true;
        var extra = -1;
        using var emptyText = OrtValue.CreateTensorValueFromMemory(Array.Empty<float>(), [1, 0, EmbeddingSize]);
        for (var frame = 0; frame < maxFrames; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var latent = NextLatent(previous, emptyText, ref extra, eosExtra);
            if (latent is null)
            {
                break;
            }

            previous = latent;
            batch.Add(latent);
            if (batch.Count >= (first ? FirstBatch : MaxBatch))
            {
                pipeline.Add(Flatten(batch));
                first = false;
            }
        }

        if (batch.Count > 0)
        {
            pipeline.Add(Flatten(batch));
        }

        pipeline.Complete();
    }

    private float[]? NextLatent(float[] previous, OrtValue emptyText, ref int extra, int eosExtra)
    {
        using var sequence = OrtValue.CreateTensorValueFromMemory(previous, [1, 1, LatentSize]);
        var outputs = _main.Run(_run, new Dictionary<string, OrtValue> { ["sequence"] = sequence, ["text_embeddings"] = emptyText });
        try
        {
            var eos = outputs["eos_logit"].GetTensorDataAsSpan<float>()[0];
            if (extra < 0 && eos > EosThreshold)
            {
                extra = 0;
            }

            if (extra >= 0 && ++extra > eosExtra)
            {
                return null;
            }

            return Flow(outputs["conditioning"]);
        }
        finally
        {
            DisposeAll(outputs.Values);
        }
    }

    private static void DisposeAll(IEnumerable<OrtValue> values)
    {
        foreach (var value in values)
        {
            value.Dispose();
        }
    }

    private float[] Flow(OrtValue condition)
    {
        var x = new float[LatentSize];
        for (var i = 0; i < x.Length; i++)
        {
            x[i] = Gaussian() * _noise;
        }

        var dt = 1f / _steps;
        for (var step = 0; step < _steps; step++)
        {
            using var s = OrtValue.CreateTensorValueFromMemory(new[] { step * dt }, [1, 1]);
            using var t = OrtValue.CreateTensorValueFromMemory(new[] { (step + 1) * dt }, [1, 1]);
            using var current = OrtValue.CreateTensorValueFromMemory((float[])x.Clone(), [1, LatentSize]);
            using var direction = _flow.Run(_run, ["c", "s", "t", "x"], [condition, s, t, current], ["flow_dir"]);
            var values = direction[0].GetTensorDataAsSpan<float>();
            for (var i = 0; i < x.Length; i++)
            {
                x[i] += values[i] * dt;
            }
        }

        return x;
    }

    private static float[] Flatten(List<float[]> batch)
    {
        var latents = new float[batch.Count * LatentSize];
        for (var i = 0; i < batch.Count; i++)
        {
            batch[i].CopyTo(latents, i * LatentSize);
        }

        batch.Clear();
        return latents;
    }

    private void Decode(float[] latents, List<float> samples)
    {
        using var latent = OrtValue.CreateTensorValueFromMemory(latents, [1, latents.Length / LatentSize, LatentSize]);
        var outputs = _decoder.Run(_decodeRun, new Dictionary<string, OrtValue> { ["latent"] = latent });
        foreach (var (name, output) in outputs)
        {
            if (name == "audio_frame")
            {
                foreach (var sample in output.GetTensorDataAsSpan<float>())
                {
                    samples.Add(sample);
                }
            }

            output.Dispose();
        }
    }

    private float Gaussian()
    {
        double u1;
        do
        {
            u1 = _random.NextDouble();
        }
        while (u1 <= 1e-10);
        return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * _random.NextDouble()));
    }
}
