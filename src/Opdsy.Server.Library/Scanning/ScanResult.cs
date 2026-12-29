namespace Opdsy.Server.Library.Scanning;

public enum ScanOutcome
{
    Completed,
    Offline,
    NotConfigured,
}

public sealed class ScanCounters
{
    public int Processed { get; set; }
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Moved { get; set; }
    public int Restored { get; set; }
    public int Replaced { get; set; }
    public int MarkedMissing { get; set; }
    public int Purged { get; set; }
    public int Failed { get; set; }
}

public sealed record ScanResult(int LibraryId, int? ScanId, ScanOutcome Outcome, bool Resumed, ScanCounters Counters);
