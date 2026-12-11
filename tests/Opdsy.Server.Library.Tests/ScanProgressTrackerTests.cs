using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class ScanProgressTrackerTests
{
    [Fact]
    public void Progress_uses_the_known_file_count_until_discovery_finishes_then_estimates_time_left()
    {
        var clock = new ManualTimeProvider();
        var tracker = new ScanProgressTracker(clock);
        var counters = new ScanCounters();
        var run = tracker.Start(3, expected: 1000, counters);
        for (var i = 0; i < 300; i++)
        {
            run.FileFound();
        }

        counters.Processed = 100;
        clock.Advance(TimeSpan.FromSeconds(10));
        var early = tracker.Get(3)!;
        Assert.Equal((1000, false, 90), (early.Total, early.TotalIsExact, early.SecondsRemaining));

        for (var i = 0; i < 100; i++)
        {
            run.FileFound();
        }

        run.DiscoveryFinished();
        var counted = tracker.Get(3)!;
        Assert.Equal((400, true, 30), (counted.Total, counted.TotalIsExact, counted.SecondsRemaining));
        Assert.Null(tracker.Get(4));

        run.Finishing();
        Assert.Equal((ScanPhase.Finishing, default(int?)), (tracker.Get(3)!.Phase, tracker.Get(3)!.SecondsRemaining));

        tracker.Finish(run);
        Assert.Null(tracker.Get(3));
    }

    [Fact]
    public void Time_left_waits_for_enough_files_to_be_read()
    {
        var clock = new ManualTimeProvider();
        var tracker = new ScanProgressTracker(clock);
        var counters = new ScanCounters { Processed = 5 };
        tracker.Start(1, expected: 100, counters);
        clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Null(tracker.Get(1)!.SecondsRemaining);
    }
}
