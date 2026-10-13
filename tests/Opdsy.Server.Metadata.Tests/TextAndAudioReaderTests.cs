using System.Text;
using Opdsy.Server.Metadata.Audio;
using Opdsy.Server.Metadata.Text;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class TextAndAudioReaderTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TestDirectory directory = new("opdsy-text-audio-");

    [Fact]
    public async Task Markdown_front_matter_is_read()
    {
        var path = TextBooks.WriteTo(directory.Combine("notes.md"), TextBooks.Markdown());
        var reader = new MarkdownBookReader();

        var result = await reader.ReadAsync(path, Ct);
        var metadata = result.Metadata;

        Assert.Equal(MediaTypes.Markdown, reader.GetMediaType(path));
        Assert.Equal("Notes on Gardening", metadata.Title);
        Assert.Equal(["Mary Markdown", "Sam Second"], metadata.GetAuthors().Select(a => a.Name));
        Assert.Equal("<p>A short guide.</p>", metadata.Description);
        Assert.Equal(new DateOnly(2022, 7, 8), metadata.Published);
        Assert.Equal("en", metadata.Language);
        Assert.Equal(["gardening", "plants"], metadata.Subjects.Select(s => s.Name));
        Assert.Equal(new BookSeries("Green Fingers", 2m), metadata.Series);
        Assert.Null(result.Cover);
        Assert.Null(await reader.ReadCoverAsync(path, Ct));
    }

    [Theory]
    [InlineData("# The Heading\n\nBody", "The Heading")]
    [InlineData("---\nauthor: Solo\n---\n# From *Heading*\n", "From Heading")]
    [InlineData("---\ntitle: Dots\n...\nBody", "Dots")]
    [InlineData("---\nunterminated: yes\n# Heading", "Heading")]
    [InlineData("Just text", null)]
    [InlineData("---\n- a\n- b\n---\n# Listed", "Listed")]
    public void Markdown_title_falls_back_to_the_first_heading(string text, string? expected) =>
        Assert.Equal(expected, MarkdownBookReader.Parse(text).Title);

    [Fact]
    public async Task Markdown_with_invalid_yaml_or_binary_content_raises_invalid_book()
    {
        var yaml = TextBooks.WriteTo(directory.Combine("bad.md"), "---\ntitle: [unclosed\n---\n");
        var binary = HostileFormats.WriteTo(directory.Combine("binary.md"), [0x41, 0x00, 0x42]);
        var reader = new MarkdownBookReader();

        await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(yaml, Ct));
        await Assert.ThrowsAsync<InvalidBookException>(() => reader.ReadAsync(binary, Ct));
    }

    [Fact]
    public async Task Gutenberg_style_text_headers_are_read()
    {
        var path = TextBooks.WriteTo(directory.Combine("tale.txt"), TextBooks.PlainText().Replace("\n", "\r\n", StringComparison.Ordinal));
        var reader = new PlainTextBookReader();

        var result = await reader.ReadAsync(path, Ct);
        var metadata = result.Metadata;

        Assert.Equal(MediaTypes.PlainText, reader.GetMediaType(path));
        Assert.Equal("The Gutenberg Tale", metadata.Title);
        Assert.Equal(["Gus Gutenberg"], metadata.GetAuthors().Select(a => a.Name));
        Assert.Contains(new BookContributor("Tina Translator", ContributorRoles.Translator), metadata.Contributors);
        Assert.Equal("en", metadata.Language);
        Assert.Equal(new DateOnly(2004, 1, 5), metadata.Published);
        Assert.Null(await reader.ReadCoverAsync(path, Ct));
    }

    [Theory]
    [InlineData("English", "en")]
    [InlineData("FR", "fr")]
    [InlineData("Klingon", null)]
    [InlineData(null, null)]
    public void Text_language_names_are_mapped(string? value, string? expected) =>
        Assert.Equal(expected, PlainTextBookReader.Language(value));

    [Theory]
    [InlineData("Release Date: 2001", 2001, 1, 1)]
    [InlineData("Release Date: March 2010", 2010, 3, 1)]
    [InlineData("Original publication: 1999-12-31", 1999, 12, 31)]
    public void Text_release_dates_are_parsed(string line, int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), PlainTextBookReader.Parse(line).Published);

    [Fact]
    public async Task Binary_text_files_raise_invalid_book()
    {
        var path = HostileFormats.WriteTo(directory.Combine("binary.txt"), HostileFormats.Garbage());

        await Assert.ThrowsAsync<InvalidBookException>(() => new PlainTextBookReader().ReadAsync(path, Ct));
    }

    [Fact]
    public async Task Text_with_utf8_bom_is_read()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("Title: Bom Book\n")).ToArray();
        var path = HostileFormats.WriteTo(directory.Combine("bom.txt"), bytes);

        var result = await new PlainTextBookReader().ReadAsync(path, Ct);

        Assert.Equal("Bom Book", result.Metadata.Title);
    }

    [Fact]
    public async Task Audio_tags_artwork_chapters_and_duration_are_read()
    {
        var builder = new AudioBuilder
        {
            Title = "Track One",
            Album = "The Audio Book",
            Artist = "Anna Author",
            Composer = "Ned Narrator",
            Comment = "Listen closely.",
            Genre = "Thriller",
            TrackNumber = 1,
            DiscNumber = 1,
            Cover = TestImages.Jpeg(64, 64),
        };
        builder.Chapters.Add(("Opening", 0));
        builder.Chapters.Add(("Middle", 1000));
        var path = builder.WriteTo(directory.Combine("track.mp3"));
        var reader = new AudioBookReader();

        var result = await reader.ReadAsync(path, Ct);
        var metadata = result.Metadata;

        Assert.Equal("audio/mpeg", reader.GetMediaType(path));
        Assert.Equal("The Audio Book", metadata.Title);
        Assert.Equal(["Anna Author"], metadata.GetAuthors().Select(a => a.Name));
        Assert.Contains(new BookContributor("Ned Narrator", ContributorRoles.Narrator), metadata.Contributors);
        Assert.Equal("<p>Listen closely.</p>", metadata.Description);
        Assert.Equal(["Thriller"], metadata.Subjects.Select(s => s.Name));
        Assert.True(metadata.Duration > 2);
        Assert.Equal(["auditory"], metadata.Accessibility!.AccessModes);
        Assert.Equal(["Opening", "Middle"], metadata.Chapters.Select(c => c.Title));
        Assert.Equal(1d, metadata.Chapters[1].Start);
        Assert.Equal(new BookTrack(1, 1, "The Audio Book", true) { Title = "Track One", Bitrate = 128 }, metadata.Track);
        Assert.Equal((64, 64), TestImages.Measure(result.Cover!));
        Assert.NotNull(await reader.ReadCoverAsync(path, Ct));
    }

    [Fact]
    public async Task Audio_without_tags_uses_the_file_name_as_a_single_chapter()
    {
        var path = HostileFormats.WriteTo(directory.Combine("bare.mp3"), AudioBuilder.RawMp3(60));

        var result = await new AudioBookReader().ReadAsync(path, Ct);

        Assert.Equal("bare", result.Metadata.Title);
        Assert.Equal([new BookChapter("bare", 0)], result.Metadata.Chapters);
        Assert.Null(result.Cover);
    }

    [Fact]
    public async Task Oversized_audio_artwork_is_skipped()
    {
        var path = new AudioBuilder { Title = "Art", Cover = TestImages.Png(200, 200) }.WriteTo(directory.Combine("art.mp3"));

        var result = await new AudioBookReader(new FormatLimits { MaxCoverBytes = 10 }).ReadAsync(path, Ct);

        Assert.Null(result.Cover);
    }

    [Theory]
    [InlineData("garbage.mp3")]
    [InlineData("garbage.m4b")]
    [InlineData("garbage.flac")]
    public async Task Corrupt_audio_raises_invalid_book(string name)
    {
        var path = HostileFormats.WriteTo(directory.Combine(name), HostileFormats.Garbage(512));

        await Assert.ThrowsAsync<InvalidBookException>(() => new AudioBookReader().ReadAsync(path, Ct));
    }

    [Theory]
    [InlineData("a.mp3", true)]
    [InlineData("a.M4A", true)]
    [InlineData("a.m4b", false)]
    [InlineData("a.epub", false)]
    public void Grouped_tracks_exclude_m4b(string path, bool expected) =>
        Assert.Equal(expected, AudioBookReader.IsGroupedTrack(path));

    [Fact]
    public void Audiobook_tracks_are_ordered_and_combined()
    {
        static AudiobookTrack Track(string path, int? disc, int? number, double duration, string? album = "Album", byte[]? cover = null) =>
            new(path, new BookReadResult(
                new BookMetadata
                {
                    Title = album,
                    Contributors = [new BookContributor("Reader", ContributorRoles.Author)],
                    Duration = duration,
                    Chapters = [new BookChapter(Path.GetFileNameWithoutExtension(path), 0)],
                    Track = new BookTrack(disc, number, album, cover is not null),
                },
                cover));

        var cover = new byte[] { 1, 2, 3 };
        var tracks = new[]
        {
            Track("dir/track10.mp3", null, null, 5),
            Track("dir/track2.mp3", null, null, 5),
            Track("dir/b.mp3", 1, 2, 10, cover: cover),
            Track("dir/a.mp3", 1, 1, 10),
            Track("dir/z.mp3", 2, 1, 10),
            new AudiobookTrack("dir/broken.mp3", null),
        };

        var ordered = AudiobookAssembler.Order(tracks);
        var combined = AudiobookAssembler.Combine(ordered, "Folder Name");

        Assert.Equal(["a.mp3", "b.mp3", "z.mp3", "broken.mp3", "track2.mp3", "track10.mp3"], ordered.Select(t => Path.GetFileName(t.RelativePath)));
        Assert.Equal("Album", combined.Metadata.Title);
        Assert.Equal(40d, combined.Metadata.Duration);
        Assert.Equal([0d, 10d, 20d, 30d, 30d, 35d], combined.Metadata.Chapters.Select(c => c.Start));
        Assert.Equal("broken", combined.Metadata.Chapters[3].Title);
        Assert.Same(cover, combined.Cover);
        Assert.Null(combined.Metadata.Track);
        Assert.Equal(["auditory"], combined.Metadata.Accessibility!.AccessModes);
    }

    [Fact]
    public void Audiobook_without_album_uses_the_directory_name()
    {
        var combined = AudiobookAssembler.Combine([new AudiobookTrack("x/1.mp3", null)], " Folder ");

        Assert.Equal("Folder", combined.Metadata.Title);
        Assert.Null(combined.Metadata.Duration);
        Assert.Null(combined.Cover);
    }

    public void Dispose() => directory.Dispose();
}
