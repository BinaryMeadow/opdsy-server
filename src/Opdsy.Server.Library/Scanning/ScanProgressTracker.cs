namespace Opdsy.Server.Library.Scanning;

public enum ScanPhase
{
    Reading,
    Finishing,
}

public sealed record ScanProgress(
    int LibraryId,
    ScanPhase Phase,
    int Processed,
    int Total,
    bool TotalIsExact,
    int Failed,
    DateTimeOffset StartedAt,
    int? SecondsRemaining);

public sealed class ScanProgressTracker(TimeProvider timeProvider)
{
    private const int MinimumSample = 20;
    private static readonly TimeSpan MinimumElapsed = TimeSpan.FromSeconds(5);
    private ScanRun? current;

    public ScanRun Start(int libraryId, int expected, ScanCounters counters)
    {
        var run = new ScanRun(libraryId, expected, counters, timeProvider.GetUtcNow());
        Volatile.Write(ref current, run);
        return run;
    }

    public void Finish(ScanRun run) => Interlocked.CompareExchange(ref current, null, run);

    public ScanProgress? Get(int libraryId)
    {
        var run = Volatile.Read(ref current);
        if (run is null || run.LibraryId != libraryId)
        {
            return null;
        }

        var processed = run.Counters.Processed;
        var exact = run.Counted;
        var total = Math.Max(processed, exact ? run.Discovered : Math.Max(run.Expected, run.Discovered));
        var elapsed = timeProvider.GetUtcNow() - run.StartedAt;
        int? remaining = run.Phase == ScanPhase.Reading && processed >= MinimumSample && elapsed >= MinimumElapsed
            ? (int)Math.Ceiling((total - processed) * elapsed.TotalSeconds / processed)
            : null;
        return new ScanProgress(libraryId, run.Phase, processed, total, exact, run.Counters.Failed, run.StartedAt, remaining);
    }
}

public sealed class ScanRun(int libraryId, int expected, ScanCounters counters, DateTimeOffset startedAt)
{
    private int discovered;
    private volatile bool counted;
    private volatile ScanPhase phase;

    public int LibraryId => libraryId;
    public int Expected => expected;
    public ScanCounters Counters => counters;
    public DateTimeOffset StartedAt => startedAt;
    public int Discovered => Volatile.Read(ref discovered);
    public bool Counted => counted;
    public ScanPhase Phase => phase;

    public void FileFound() => Interlocked.Increment(ref discovered);

    public void DiscoveryFinished() => counted = true;

    public void Finishing() => phase = ScanPhase.Finishing;
}
