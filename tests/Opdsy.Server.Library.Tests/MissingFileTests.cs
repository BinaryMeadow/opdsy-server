using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Covers;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class MissingFileTests
{
    private static readonly string[] WalkDirectories = ["a", "b", "c"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deleted_file_is_marked_unavailable_then_purged_after_grace_period()
    {
        await using var harness = await LibraryHarness.CreateAsync(s => s["Opdsy:Scanning:MissingGracePeriod"] = "7.00:00:00");
        harness.AddBook("keep.epub");
        harness.AddBook("gone.epub", new EpubBuilder { Title = "Gone" }.WithCover(50, 80));
        await harness.ScanAsync();
        File.Delete(harness.Book("gone.epub"));

        var first = await harness.ScanAsync();
        var gone = (await harness.FilesAsync()).Single(f => f.RelativePath == "gone.epub");
        Assert.Equal(1, first.Counters.MarkedMissing);
        Assert.True(gone.IsMissing);
        Assert.Equal(harness.Clock.GetUtcNow(), gone.MissingSince);
        Assert.Equal(harness.Clock.GetUtcNow(), gone.Publication!.UnavailableSince);

        harness.Clock.Advance(TimeSpan.FromDays(6));
        var early = await harness.ScanAsync();
        Assert.Equal(0, early.Counters.Purged);
        Assert.Equal(2, (await harness.PublicationsAsync()).Count);

        harness.Clock.Advance(TimeSpan.FromDays(1));
        var late = await harness.ScanAsync();
        var remaining = await harness.PublicationsAsync();
        var counts = await harness.QueryAsync(async db => (
            Images: await db.Images.CountAsync(Ct),
            Links: await db.PublicationContributors.CountAsync(Ct)));

        Assert.Equal(1, late.Counters.Purged);
        Assert.Equal("keep", Assert.Single(remaining).Title);
        Assert.Equal(0, counts.Images);
        Assert.Equal(1, counts.Links);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(harness.Config, "cache"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Incomplete_walk_does_not_mark_unreached_files_missing()
    {
        await using var harness = await LibraryHarness.CreateAsync(s => s["Opdsy:Scanning:MissingGracePeriod"] = "00:00:00");
        harness.AddBook("a.epub");
        harness.AddBook("b.epub");
        await harness.ScanAsync();
        var before = await harness.FilesAsync();

        var counters = new ScanCounters();
        await harness.QueryAsync(async db =>
        {
            var library = await db.Libraries.SingleAsync(Ct);
            var scan = new LibraryScan { LibraryId = library.Id, StartedAt = harness.Clock.GetUtcNow() };
            db.LibraryScans.Add(scan);
            await db.SaveChangesAsync(Ct);
            var root = new LibraryRoot(library.Id, library.RootPath, library.IncludePatterns, library.ExcludePatterns);
            await harness.Services.GetRequiredService<ScanFinaliser>().FinaliseAsync(db, root, scan, counters, false, Ct);
            return 0;
        });

        var after = await harness.FilesAsync();
        Assert.Equal(0, counters.MarkedMissing);
        Assert.Equal(0, counters.Purged);
        Assert.All(after, f => Assert.False(f.IsMissing));
        Assert.Equal(before.Select(f => f.PublicationId), after.Select(f => f.PublicationId));
    }

    [Fact]
    public void Directory_vanishing_mid_walk_is_skipped()
    {
        using var directory = new TestDirectory("opdsy-walk-");
        foreach (var name in WalkDirectories)
        {
            Directory.CreateDirectory(Path.Combine(directory.Path, name));
            File.WriteAllText(Path.Combine(directory.Path, name, "book.epub"), "x");
        }

        var root = new LibraryRoot(1, directory.Path, [], []);
        var found = new List<string>();
        foreach (var file in root.EnumerateFiles(_ => true))
        {
            if (found.Count == 0)
            {
                var other = WalkDirectories.First(n => !file.StartsWith(n + "/", StringComparison.Ordinal));
                Directory.Delete(Path.Combine(directory.Path, other), true);
            }

            found.Add(file);
        }

        Assert.Equal(2, found.Count);
    }

    [Fact]
    public async Task File_returning_within_grace_period_is_restored()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub");
        harness.AddBook("b.epub");
        await harness.ScanAsync();
        var original = (await harness.FilesAsync()).Single(f => f.RelativePath == "a.epub");
        File.Move(harness.Book("a.epub"), harness.Scratch + "/parked.epub");
        await harness.ScanAsync();

        File.Move(harness.Scratch + "/parked.epub", harness.Book("a.epub"));
        var result = await harness.ScanAsync();
        var restored = (await harness.FilesAsync()).Single(f => f.RelativePath == "a.epub");

        Assert.Equal(1, result.Counters.Restored);
        Assert.False(restored.IsMissing);
        Assert.Null(restored.MissingSince);
        Assert.Null(restored.Publication!.UnavailableSince);
        Assert.Equal(original.PublicationId, restored.PublicationId);
    }

    [Fact]
    public async Task Missing_file_that_reappears_elsewhere_is_a_move()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub");
        harness.AddBook("b.epub");
        await harness.ScanAsync();
        var original = (await harness.FilesAsync()).Single(f => f.RelativePath == "a.epub");
        File.Move(harness.Book("a.epub"), harness.Scratch + "/parked.epub");
        await harness.ScanAsync();

        File.Move(harness.Scratch + "/parked.epub", harness.Book("elsewhere.epub"));
        var result = await harness.ScanAsync();
        var moved = (await harness.FilesAsync()).Single(f => f.RelativePath == "elsewhere.epub");

        Assert.Equal(1, result.Counters.Moved);
        Assert.Equal(original.Id, moved.Id);
        Assert.False(moved.IsMissing);
        Assert.Null(moved.Publication!.UnavailableSince);
    }

    [Fact]
    public async Task Renamed_and_moved_books_keep_their_reading_progress()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub");
        harness.AddBook("b.epub", new EpubBuilder { Title = "B" });
        await harness.ScanAsync();
        var before = await harness.PublicationsAsync();
        await harness.QueryAsync(async db =>
        {
            var user = new User { UserName = "reader", PasswordHash = "unused" };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            foreach (var publication in before)
            {
                db.ReadingProgress.Add(new ReadingProgress
                {
                    UserId = user.Id,
                    PublicationId = publication.Id,
                    Progression = 0.5,
                    Modified = harness.Clock.GetUtcNow(),
                    UpdatedAt = harness.Clock.GetUtcNow(),
                });
            }

            return await db.SaveChangesAsync(Ct);
        });

        Directory.CreateDirectory(harness.Book("moved"));
        File.Move(harness.Book("a.epub"), harness.Book("moved/renamed.epub"));
        File.Move(harness.Book("b.epub"), harness.Book("moved/b.epub"));
        var result = await harness.ScanAsync();
        var files = await harness.FilesAsync();
        var progress = await harness.QueryAsync(db => db.ReadingProgress.AsNoTracking().ToListAsync(Ct));

        Assert.Equal(2, result.Counters.Moved);
        Assert.Equal(["moved/b.epub", "moved/renamed.epub"], files.Select(f => f.RelativePath).Order());
        Assert.Equal(before.Select(p => p.Id).Order(), files.Select(f => f.Publication!.Id).Order());
        Assert.Equal(before.Select(p => p.Id).Order(), progress.Select(p => p.PublicationId).Order());
        Assert.All(progress, p => Assert.Equal(0.5, p.Progression));
    }

    [Fact]
    public async Task Purging_a_book_removes_its_unused_authors_series_tags_and_custom_cover()
    {
        await using var harness = await LibraryHarness.CreateAsync(s => s["Opdsy:Scanning:MissingGracePeriod"] = "00:00:00");
        harness.AddBook("keep.epub", new EpubBuilder { Title = "Keep", CalibreSeries = ("Shared", "1"), Subjects = { "Shared" } });
        var gone = new EpubBuilder { Title = "Gone", CalibreSeries = ("Only gone", "1"), Subjects = { "Only gone", "Shared" } };
        gone.Authors.Add(new EpubAuthor("Solo Author", "Author, Solo"));
        harness.AddBook("gone.epub", gone);
        await harness.ScanAsync();
        var custom = new CustomCoverStore(Path.Combine(harness.Config, CustomCoverStore.DirectoryName));
        var goneId = (await harness.PublicationsAsync()).Single(p => p.Title == "Gone").Identifier;
        await custom.WriteAsync(goneId, [1, 2, 3], Ct);

        File.Delete(harness.Book("gone.epub"));
        await harness.ScanAsync();
        var names = await harness.QueryAsync(async db => (
            Authors: await db.Contributors.Select(c => c.Name).ToListAsync(Ct),
            Series: await db.Series.Select(c => c.Name).ToListAsync(Ct),
            Tags: await db.Tags.Select(c => c.Name).ToListAsync(Ct)));

        Assert.Equal(["Jane Writer"], names.Authors);
        Assert.Equal(["Shared"], names.Series);
        Assert.Equal(["Shared"], names.Tags);
        Assert.False(custom.Exists(goneId));
    }

    [Fact]
    public async Task Scan_history_is_capped_per_library()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub");
        for (var i = 0; i < ScanFinaliser.ScanHistoryPerLibrary + 5; i++)
        {
            await harness.ScanAsync();
        }

        var ids = await harness.QueryAsync(db => db.LibraryScans.OrderBy(s => s.Id).Select(s => s.Id).ToListAsync(Ct));

        Assert.Equal(ScanFinaliser.ScanHistoryPerLibrary, ids.Count);
        Assert.Equal(6, ids[0]);
    }

    [Fact]
    public async Task Missing_root_marks_library_offline_and_never_purges()
    {
        await using var harness = await LibraryHarness.CreateAsync(s => s["Opdsy:Scanning:MissingGracePeriod"] = "00:00:00");
        harness.AddBook("a.epub");
        await harness.ScanAsync();
        Directory.Move(harness.Books, harness.Books + "-unmounted");

        harness.Clock.Advance(TimeSpan.FromDays(30));
        var result = await harness.ScanAsync();
        var files = await harness.FilesAsync();
        var library = await harness.QueryAsync(db => db.Libraries.AsNoTracking().SingleAsync(Ct));

        Assert.Equal(ScanOutcome.Offline, result.Outcome);
        Assert.True(library.IsOffline);
        Assert.False(Assert.Single(files).IsMissing);

        Directory.Move(harness.Books + "-unmounted", harness.Books);
        var back = await harness.ScanAsync();
        Assert.Equal(ScanOutcome.Completed, back.Outcome);
        Assert.False((await harness.QueryAsync(db => db.Libraries.AsNoTracking().SingleAsync(Ct))).IsOffline);
    }

    [Fact]
    public async Task Empty_root_with_known_books_is_treated_as_an_unmounted_volume()
    {
        await using var harness = await LibraryHarness.CreateAsync(s => s["Opdsy:Scanning:MissingGracePeriod"] = "00:00:00");
        harness.AddBook("a.epub");
        await harness.ScanAsync();
        File.Delete(harness.Book("a.epub"));

        var result = await harness.ScanAsync();

        Assert.Equal(ScanOutcome.Offline, result.Outcome);
        Assert.Single(await harness.PublicationsAsync());
    }

    [Fact]
    public async Task Empty_new_library_completes()
    {
        await using var harness = await LibraryHarness.CreateAsync();

        var result = await harness.ScanAsync();

        Assert.Equal(ScanOutcome.Completed, result.Outcome);
    }
}
