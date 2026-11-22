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
}
