using Opdsy.Server.Metadata.Audio;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class AudiobookFixtureTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TestDirectory directory = new("opdsy-m4b-");

    [Fact]
    public async Task Hand_built_m4b_chapters_tags_and_duration_are_read()
    {
        var builder = new M4bBuilder { Title = "Chapter Book", Album = "Chapter Book", Artist = "Mia Author", DurationSeconds = 600 };
        builder.Chapters.Add(("Prologue", 0));
        builder.Chapters.Add(("Part One", 125.5));
        builder.Chapters.Add(("Beyond the end", 900));
        var path = builder.WriteTo(directory.Combine("book.m4b"));
        var reader = new AudioBookReader();

        var result = await reader.ReadAsync(path, Ct);
        var metadata = result.Metadata;

        Assert.Equal("audio/mp4", reader.GetMediaType(path));
        Assert.Equal("Chapter Book", metadata.Title);
        Assert.Equal(["Mia Author"], metadata.GetAuthors().Select(a => a.Name));
        Assert.InRange(metadata.Duration!.Value, 599.9, 600.1);
        Assert.Equal(["Prologue", "Part One"], metadata.Chapters.Select(c => c.Title));
        Assert.InRange(metadata.Chapters[1].Start, 125.4, 125.6);
        Assert.Equal("Chapter Book", metadata.Track!.Title);
    }

    [Fact]
    public async Task Low_bitrate_mp3_duration_is_read()
    {
        var path = new AudioBuilder { Title = "Long", Album = "Long", LowBitrate = true, Frames = 10_000 }.WriteTo(directory.Combine("long.mp3"));

        var result = await new AudioBookReader().ReadAsync(path, Ct);

        Assert.InRange(result.Metadata.Duration!.Value, 359, 361);
        Assert.Equal(8, result.Metadata.Track!.Bitrate);
    }

    [Fact]
    public void Mp3_trimmer_keeps_the_tag_and_whole_frames_up_to_the_limit()
    {
        var tag = new byte[] { (byte)'I', (byte)'D', (byte)'3', 4, 0, 0, 0, 0, 0, 10, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
        var data = tag.Concat(AudioBuilder.LowBitrateMp3(100)).ToArray();

        using var stream = new MemoryStream(data);
        var excerpt = Mp3Trimmer.Trim(stream, 1.0);

        Assert.NotNull(excerpt);
        Assert.Equal(new ByteSpan(0, 20), excerpt.Spans[0]);
        Assert.Equal(20, excerpt.Spans[1].Offset);
        Assert.Equal(28 * 36, excerpt.Spans[1].Length);
        Assert.Equal(1.008, excerpt.Duration, 3);
        Assert.Equal(20 + 28 * 36, excerpt.Length);
    }

    [Fact]
    public void Mp3_trimmer_stops_at_the_end_of_short_audio()
    {
        using var stream = new MemoryStream(AudioBuilder.RawMp3(10));
        var excerpt = Mp3Trimmer.Trim(stream, 300);

        Assert.NotNull(excerpt);
        Assert.Single(excerpt.Spans);
        Assert.Equal(4170, excerpt.Length);
        Assert.Equal(10 * 1152 / 44100d, excerpt.Duration, 3);
    }

    [Fact]
    public void Mp3_trimmer_skips_a_xing_header_frame()
    {
        var frames = AudioBuilder.RawMp3(5);
        "Xing"u8.CopyTo(frames.AsSpan(36));

        using var stream = new MemoryStream(frames);
        var excerpt = Mp3Trimmer.Trim(stream, 300);

        Assert.NotNull(excerpt);
        Assert.Equal(new ByteSpan(417, 4 * 417), excerpt.Spans.Single());
    }

    [Fact]
    public void Mp3_trimmer_rejects_data_without_frames()
    {
        using var silence = new MemoryStream(new byte[2048]);
        using var truncated = new MemoryStream([0xFF, 0xFB, 0x90]);

        Assert.Null(Mp3Trimmer.Trim(silence, 10));
        Assert.Null(Mp3Trimmer.Trim(truncated, 10));
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xFB, 0x90, 0x64 }, 417, 1152, 44100)]
    [InlineData(new byte[] { 0xFF, 0xF3, 0x18, 0xC0 }, 36, 576, 16000)]
    [InlineData(new byte[] { 0xFF, 0xE3, 0x18, 0xC0 }, 72, 576, 8000)]
    [InlineData(new byte[] { 0xFF, 0xFD, 0x90, 0x00 }, 522, 1152, 44100)]
    [InlineData(new byte[] { 0xFF, 0xFF, 0x90, 0x00 }, 312, 384, 44100)]
    public void Mp3_frame_headers_are_parsed(byte[] header, int length, int samples, int sampleRate)
    {
        Assert.Equal(new Mp3Frame(length, samples, sampleRate), Mp3Trimmer.Parse(header));
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xFB, 0xF0, 0x00 })]
    [InlineData(new byte[] { 0xFF, 0xFB, 0x0C, 0x00 })]
    [InlineData(new byte[] { 0xFF, 0xEB, 0x90, 0x00 })]
    [InlineData(new byte[] { 0xFF, 0xF9, 0x90, 0x00 })]
    [InlineData(new byte[] { 0xFE, 0xFB, 0x90, 0x00 })]
    public void Invalid_mp3_frame_headers_are_rejected(byte[] header)
    {
        Assert.Null(Mp3Trimmer.Parse(header));
    }

    public void Dispose() => directory.Dispose();
}
