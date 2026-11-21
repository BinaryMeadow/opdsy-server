using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Library.Tests;

public sealed class ScanCoordinatorTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Watcher_picks_up_add_rename_move_and_delete()
    {
        await using var harness = await LibraryHarness.CreateAsync(
            s =>
            {
                s["Opdsy:Scanning:WatcherEnabled"] = "true";
                s["Opdsy:Scanning:WatcherDebounce"] = "00:00:00.200";
            },
            realTime: true);
        harness.AddBook("first.epub");
        var coordinator = harness.Services.GetRequiredService<ScanCoordinator>();
        var initial = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        coordinator.ScanCompleted += (_, _) => initial.TrySetResult();
        await coordinator.StartAsync(Ct);
        try
        {
            await initial.Task.WaitAsync(Patience, Ct);
            await Task.Delay(TimeSpan.FromSeconds(1), Ct);
            await WaitForAsync(harness, files => files.Any(f => f.RelativePath == "first.epub"));
            var publicationId = (await harness.FilesAsync()).Single().PublicationId;

            harness.AddBook("added.epub");
            await WaitForAsync(harness, files => files.Any(f => f.RelativePath == "added.epub"));

            File.Move(harness.Book("first.epub"), harness.Book("renamed.epub"));
            await WaitForAsync(harness, files => files.Any(f => f.RelativePath == "renamed.epub" && f.PublicationId == publicationId));

            Directory.CreateDirectory(harness.Book("shelf"));
            File.Move(harness.Book("renamed.epub"), harness.Book("shelf/renamed.epub"));
            await WaitForAsync(harness, files => files.Any(f => f.RelativePath == "shelf/renamed.epub" && f.PublicationId == publicationId));

            File.Delete(harness.Book("added.epub"));
            await WaitForAsync(harness, files => files.Any(f => f.RelativePath == "added.epub" && f.IsMissing));
        }
        finally
        {
            await coordinator.StopAsync(Ct);
        }
    }

    [Fact]
    public async Task Reconciliation_catches_changes_when_watcher_is_disabled()
    {
        await using var harness = await LibraryHarness.CreateAsync(s => s["Opdsy:Scanning:ReconciliationInterval"] = "01:00:00");
        harness.AddBook("first.epub");
        harness.AddBook("doomed.epub");
        var coordinator = harness.Services.GetRequiredService<ScanCoordinator>();
        var completed = 0;
        coordinator.ScanCompleted += (_, _) => Interlocked.Increment(ref completed);
        await coordinator.StartAsync(Ct);
        try
        {
            await WaitForAsync(harness, files => files.Count == 2);
            await WaitUntilAsync(() => Volatile.Read(ref completed) == 1);
            var publicationId = (await harness.FilesAsync()).Single(f => f.RelativePath == "first.epub").PublicationId;

            harness.AddBook("added.epub");
            File.Move(harness.Book("first.epub"), harness.Book("renamed.epub"));
            File.Delete(harness.Book("doomed.epub"));
            await Task.Delay(300, Ct);
            Assert.DoesNotContain(await harness.FilesAsync(), f => f.RelativePath == "added.epub");

            harness.Clock.Advance(TimeSpan.FromHours(1));
            await WaitUntilAsync(() => Volatile.Read(ref completed) == 2);
            var files = await harness.FilesAsync();

            Assert.Contains(files, f => f.RelativePath == "added.epub");
            Assert.Contains(files, f => f.RelativePath == "renamed.epub" && f.PublicationId == publicationId);
            Assert.Contains(files, f => f.RelativePath == "doomed.epub" && f.IsMissing);
        }
        finally
        {
            await coordinator.StopAsync(Ct);
        }
    }

    [Fact]
    public async Task Duplicate_requests_are_coalesced_and_unknown_libraries_are_ignored()
    {
        await using var harness = await LibraryHarness.CreateAsync();
        harness.AddBook("a.epub");
        var coordinator = harness.Services.GetRequiredService<ScanCoordinator>();
        var results = new List<ScanResult>();
        coordinator.ScanCompleted += (_, r) =>
        {
            lock (results)
            {
                results.Add(r);
            }
        };

        var scheduler = harness.Services.GetRequiredService<ILibraryScanScheduler>();
        await coordinator.StartAsync(Ct);
        try
        {
            await WaitUntilAsync(() => Count(results) == 1);
            scheduler.RequestScan(12345);
            await WaitUntilAsync(() => Count(results) == 2);

            Assert.Contains(results, r => r.Outcome == ScanOutcome.NotConfigured && r.LibraryId == 12345);
            Assert.Same(coordinator, scheduler);
        }
        finally
        {
            await coordinator.StopAsync(Ct);
        }
    }

    [Fact]
    public async Task Changing_the_rescan_interval_restarts_the_timer_and_never_stops_it()
    {
        await using var harness = await LibraryHarness.CreateAsync(s => s["Opdsy:Scanning:ReconciliationInterval"] = "01:00:00");
        harness.AddBook("a.epub");
        var coordinator = harness.Services.GetRequiredService<ScanCoordinator>();
        var schedule = harness.Services.GetRequiredService<ScanSchedule>();
        var completed = 0;
        coordinator.ScanCompleted += (_, _) => Interlocked.Increment(ref completed);
        await coordinator.StartAsync(Ct);
        try
        {
            await WaitUntilAsync(() => Volatile.Read(ref completed) == 1);

            await schedule.UpdateAsync(null, "02:00:00", Ct);
            harness.Clock.Advance(TimeSpan.FromHours(1));
            await Task.Delay(300, Ct);
            Assert.Equal(1, Volatile.Read(ref completed));

            harness.Clock.Advance(TimeSpan.FromHours(1));
            await WaitUntilAsync(() => Volatile.Read(ref completed) == 2);

            await schedule.UpdateAsync(null, ScanSchedule.Never, Ct);
            harness.Clock.Advance(TimeSpan.FromDays(31));
            await Task.Delay(300, Ct);
            Assert.Equal(2, Volatile.Read(ref completed));
            Assert.Null((await schedule.LoadAsync(Ct)).ReconciliationInterval);
        }
        finally
        {
            await coordinator.StopAsync(Ct);
        }
    }

    [Fact]
    public async Task Turning_the_watcher_on_and_off_takes_effect_without_a_restart()
    {
        await using var harness = await LibraryHarness.CreateAsync(s => s["Opdsy:Scanning:WatcherDebounce"] = "00:00:00.200", realTime: true);
        harness.AddBook("first.epub");
        var coordinator = harness.Services.GetRequiredService<ScanCoordinator>();
        var schedule = harness.Services.GetRequiredService<ScanSchedule>();
        var completed = 0;
        coordinator.ScanCompleted += (_, _) => Interlocked.Increment(ref completed);
        await coordinator.StartAsync(Ct);
        try
        {
            await WaitUntilAsync(() => Volatile.Read(ref completed) == 1);

            await schedule.UpdateAsync(true, null, Ct);
            await WaitUntilAsync(() => Volatile.Read(ref completed) == 2);
            await Task.Delay(TimeSpan.FromSeconds(1), Ct);
            harness.AddBook("watched.epub");
            await WaitForAsync(harness, files => files.Any(f => f.RelativePath == "watched.epub"));

            await schedule.UpdateAsync(false, null, Ct);
            var before = Volatile.Read(ref completed);
            harness.AddBook("unwatched.epub");
            await Task.Delay(TimeSpan.FromSeconds(2), Ct);
            Assert.Equal(before, Volatile.Read(ref completed));
            Assert.DoesNotContain(await harness.FilesAsync(), f => f.RelativePath == "unwatched.epub");
        }
        finally
        {
            await coordinator.StopAsync(Ct);
        }
    }

    private static int Count(List<ScanResult> results)
    {
        lock (results)
        {
            return results.Count;
        }
    }

    private static async Task WaitForAsync(LibraryHarness harness, Func<List<Data.Entities.LibraryFile>, bool> condition)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (DateTime.UtcNow < deadline)
        {
            if (condition(await harness.FilesAsync()))
            {
                return;
            }

            await Task.Delay(50, Ct);
        }

        Assert.Fail("Library did not reach the expected state in time: " + string.Join(", ", (await harness.FilesAsync()).Select(f => f.RelativePath + (f.IsMissing ? " (missing)" : string.Empty))));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Condition was not met in time.");
            await Task.Delay(20, Ct);
        }
    }
}
