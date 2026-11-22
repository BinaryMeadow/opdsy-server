using Opdsy.Server.Admin.Voices.Speech;

namespace Opdsy.Server.Host.Tests;

public sealed class SpeechTextTests
{
    private static int Words(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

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
