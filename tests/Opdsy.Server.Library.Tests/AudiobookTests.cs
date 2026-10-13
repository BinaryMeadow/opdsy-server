using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Library.Audiobooks;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class AudiobookTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Crc32_matches_the_standard_check_value()
    {
        Assert.Equal(0xCBF43926u, Crc32.Compute("123456789"u8));
        Assert.Equal(0u, Crc32.Compute([]));
        var crc = new Crc32();
        crc.Append("1234"u8);
        crc.Append("56789"u8);
        Assert.Equal(0xCBF43926u, crc.Value);
    }

    [Fact]
    public async Task Crc32_of_a_large_stream_matches_the_span_result()
    {
        var data = Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7)).ToArray();

        Assert.Equal(Crc32.Compute(data), await Crc32.ComputeAsync(new MemoryStream(data), Ct));
    }

    [Fact]
    public async Task Tracks_record_duration_bitrate_and_title()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        AddTracks(harness);

        await harness.ScanAsync();
        var files = await harness.FilesAsync();

        Assert.All(files, f => Assert.True(f.Duration > 3));
        Assert.All(files, f => Assert.Equal(128, f.Bitrate));
        Assert.Equal(["Part One", "Part Two", "Part Three"], files.Select(f => f.TrackTitle));
    }

    [Fact]
    public async Task A_missing_track_recomputes_the_audiobook_and_restoring_it_regroups()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        AddTracks(harness);
        await harness.ScanAsync();
        var before = Assert.Single(await harness.PublicationsAsync());
        var removed = harness.Book("Book/2.mp3");
        var kept = harness.Scratch + "/2.mp3";
        File.Move(removed, kept);

        await harness.ScanAsync();
        var after = Assert.Single(await harness.PublicationsAsync());

        Assert.Equal(before.Id, after.Id);
        Assert.True(after.Duration < before.Duration - 3);
        Assert.Equal(["1.mp3", "3.mp3"], after.Files.Where(f => !f.IsMissing).OrderBy(f => f.Position).Select(f => Path.GetFileName(f.RelativePath)));

        File.Move(kept, removed);
        await harness.ScanAsync();
        var restored = Assert.Single(await harness.PublicationsAsync());

        Assert.Equal(before.Duration!.Value, restored.Duration!.Value, 3);
        Assert.Equal(["1.mp3", "2.mp3", "3.mp3"], restored.Files.Where(f => !f.IsMissing).OrderBy(f => f.Position).Select(f => Path.GetFileName(f.RelativePath)));
    }

    [Fact]
    public async Task Checksums_are_computed_once_and_persisted()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        AddTracks(harness);
        await harness.ScanAsync();
        var files = await harness.FilesAsync();
        var ids = files.Select(f => f.Id).ToList();

        await using (var scope = harness.Services.CreateAsyncScope())
        {
            var checksums = await scope.ServiceProvider.GetRequiredService<AudiobookService>().ChecksumsAsync(ids, Ct);

            Assert.Equal(3, checksums.Count);
            Assert.Equal(Crc32.Compute(await File.ReadAllBytesAsync(harness.Book("Book/1.mp3"), Ct)), checksums[files[0].Id]);
        }

        var stored = await harness.QueryAsync(db => db.LibraryFiles.Select(f => f.Crc32).ToListAsync(Ct));
        Assert.All(stored, c => Assert.NotNull(c));
    }

    [Fact]
    public async Task Checksums_are_skipped_for_files_changed_since_the_scan()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        AddTracks(harness);
        await harness.ScanAsync();
        var files = await harness.FilesAsync();
        await File.AppendAllTextAsync(harness.Book("Book/1.mp3"), "changed", Encoding.ASCII, Ct);

        await using var scope = harness.Services.CreateAsyncScope();
        var checksums = await scope.ServiceProvider.GetRequiredService<AudiobookService>().ChecksumsAsync([.. files.Select(f => f.Id)], Ct);

        Assert.Equal(2, checksums.Count);
        Assert.False(checksums.ContainsKey(files[0].Id));
    }

    [Fact]
    public async Task Chapters_and_excerpts_are_available()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        var builder = new AudioBuilder { Title = "Solo", Album = "Solo" };
        builder.Chapters.Add(("Start", 0));
        builder.Chapters.Add(("Later", 1500));
        var path = builder.WriteTo(harness.Book("solo.mp3"));
        await harness.ScanAsync();
        var publication = Assert.Single(await harness.PublicationsAsync());

        await using var scope = harness.Services.CreateAsyncScope();
        var chapters = await scope.ServiceProvider.GetRequiredService<AudiobookService>().ChaptersAsync(publication.Id, Ct);
        var excerpt = await AudiobookService.ExcerptAsync(path, "audio/mpeg", 1, Ct);

        Assert.Equal(["Start", "Later"], chapters.Select(c => c.Title));
        Assert.NotNull(excerpt);
        Assert.InRange(excerpt.Duration, 1, 1.1);
        Assert.Null(await AudiobookService.ExcerptAsync(path, "audio/mp4", 1, Ct));
        Assert.Null(await AudiobookService.ExcerptAsync(path + ".none", "audio/mpeg", 1, Ct));
    }

    private static void AddTracks(LibraryHarness harness)
    {
        new AudioBuilder { Title = "Part One", Album = "Book", TrackNumber = 1 }.WriteTo(harness.Book("Book/1.mp3"));
        new AudioBuilder { Title = "Part Two", Album = "Book", TrackNumber = 2 }.WriteTo(harness.Book("Book/2.mp3"));
        new AudioBuilder { Title = "Part Three", Album = "Book", TrackNumber = 3 }.WriteTo(harness.Book("Book/3.mp3"));
    }
}
