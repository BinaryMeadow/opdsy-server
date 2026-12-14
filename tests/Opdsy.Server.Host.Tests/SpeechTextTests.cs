using Opdsy.Server.Admin.Voices.Speech;

namespace Opdsy.Server.Host.Tests;

public sealed class SpeechTextTests
{
    private static int Words(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    [Fact]
    public void Speech_cache_keeps_recent_clips_within_its_entry_and_byte_limits()
    {
        var cache = new SpeechCache(2, 100);
        cache.Add("pack", "pack/a", "Hello.", new byte[40]);
        cache.Add("pack", "pack/b", "Hello.", new byte[40]);
        Assert.NotNull(cache.Get("pack", "pack/a", "Hello."));

        cache.Add("pack", "pack/a", "Again.", new byte[40]);
        cache.Add("other", "other/a", "Hello.", new byte[200]);

        Assert.Equal(2, cache.Count);
        Assert.NotNull(cache.Get("pack", "pack/a", "Hello."));
        Assert.Null(cache.Get("pack", "pack/b", "Hello."));
        Assert.NotNull(cache.Get("pack", "pack/a", "Again."));
        Assert.Null(cache.Get("other", "other/a", "Hello."));

        cache.Add("pack", "pack/c", "Big.", new byte[90]);
        Assert.Equal(1, cache.Count);

        cache.Clear();
        Assert.Equal(0, cache.Count);
        Assert.Null(cache.Get("pack", "pack/c", "Big."));
    }

    [Fact]
    public void Sentences_split_on_endings_but_not_abbreviations_or_ellipses()
    {
        var sentences = PocketText.SplitSentences("Mr. Smith waited... Then he left! Did she follow? Yes.");

        Assert.Equal(["Mr. Smith waited... Then he left!", "Did she follow?", "Yes."], sentences.Select(s => s.Trim()));
    }

    [Fact]
    public void Long_sentences_split_into_chunks_within_the_token_limit()
    {
        var chunks = PocketText.Chunk("One two three, four five six seven eight nine ten. Short one.", Words, 4);

        Assert.All(chunks, chunk => Assert.True(Words(chunk.Text) <= 4));
        Assert.Equal("One two three,", chunks[0].Text);
        Assert.False(chunks[0].SentenceEnd);
        Assert.Equal("Short one.", chunks[^1].Text.Trim());
        Assert.True(chunks[^1].SentenceEnd);
        Assert.Equal(2, chunks.Count(chunk => chunk.SentenceEnd));
    }

    [Fact]
    public void Text_is_prepared_like_the_app()
    {
        var (shortText, shortExtra) = PocketText.Prepare("\u201Chello there\u201D");
        var (longText, longExtra) = PocketText.Prepare("it was a bright cold day in April");

        Assert.Equal("        Hello there.", shortText);
        Assert.Equal(5, shortExtra);
        Assert.Equal("It was a bright cold day in April.", longText);
        Assert.Equal(3, longExtra);
    }

    [Fact]
    public void Written_audio_reads_back_as_the_same_samples()
    {
        float[] samples = [0f, 0.5f, -0.5f, 0.25f];

        var wav = WaveFile.WritePcm16(samples, PocketEngine.SampleRate);
        var read = WaveFile.ReadMono(wav, PocketEngine.SampleRate);

        Assert.Equal(44 + (samples.Length * 2), wav.Length);
        Assert.Equal(samples.Length, read.Length);
        Assert.All(samples.Zip(read), pair => Assert.Equal(pair.First, pair.Second, 0.001f));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(4, 4)]
    [InlineData(18, 4)]
    public void Speech_engine_uses_one_thread_per_available_cpu_up_to_four(int processors, int threads)
    {
        Assert.Equal(threads, SpeechService.EngineThreads(processors));
    }

    [Fact]
    public void Decode_pipeline_decodes_in_order_on_another_thread_while_the_producer_continues()
    {
        var decoded = new List<int>();
        var producer = Environment.CurrentManagedThreadId;
        var decoderThreads = new HashSet<int>();
        using var release = new ManualResetEventSlim();
        using (var pipeline = new DecodePipeline<int>(item =>
        {
            decoderThreads.Add(Environment.CurrentManagedThreadId);
            release.Wait(TimeSpan.FromSeconds(5));
            decoded.Add(item);
        }))
        {
            for (var i = 0; i < 5; i++)
            {
                pipeline.Add(i);
            }

            Assert.Empty(decoded);
            release.Set();
            pipeline.Complete();
        }

        Assert.Equal([0, 1, 2, 3, 4], decoded);
        Assert.DoesNotContain(producer, decoderThreads);
    }

    [Fact]
    public void Decode_pipeline_reports_a_decode_failure_to_the_producer()
    {
        using var pipeline = new DecodePipeline<int>(item => throw new InvalidOperationException($"bad {item}"));
        pipeline.Add(1);

        var error = Assert.Throws<InvalidOperationException>(pipeline.Complete);
        Assert.Equal("bad 1", error.Message);
    }

    [Fact]
    public async Task Abandoned_decode_pipeline_waits_for_the_running_decode_and_skips_the_rest()
    {
        var token = TestContext.Current.CancellationToken;
        var decoded = new List<int>();
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var pipeline = new DecodePipeline<int>(item =>
        {
            started.Set();
            release.Wait(TimeSpan.FromSeconds(5), token);
            decoded.Add(item);
        });
        try
        {
            pipeline.Add(1);
            pipeline.Add(2);
            pipeline.Add(3);
            Assert.True(started.Wait(TimeSpan.FromSeconds(5), token));

            var disposing = Task.Run(pipeline.Dispose, token);
            await Task.Delay(100, token);
            Assert.False(disposing.IsCompleted);
            release.Set();
            await disposing.WaitAsync(TimeSpan.FromSeconds(5), token);
        }
        finally
        {
            release.Set();
            pipeline.Dispose();
        }

        Assert.Equal([1], decoded);
    }
}
