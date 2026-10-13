namespace Opdsy.Server.Admin.Logs;

public sealed record LogEntry(long Id, DateTimeOffset Timestamp, string Level, string? Category, string Message, string? Exception);

public sealed class LogBuffer
{
    public const int Capacity = 1000;
    private readonly Lock gate = new();
    private readonly Queue<LogEntry> entries = new();
    private long sequence;

    public void Add(DateTimeOffset timestamp, string level, string? category, string message, string? exception)
    {
        lock (gate)
        {
            entries.Enqueue(new LogEntry(++sequence, timestamp, level, category, message, exception));
            while (entries.Count > Capacity)
            {
                entries.Dequeue();
            }
        }
    }

    public IReadOnlyList<LogEntry> Read(string? minimumLevel, int limit)
    {
        var minimum = Rank(minimumLevel);
        lock (gate)
        {
            return [.. entries.Reverse().Where(e => Rank(e.Level) >= minimum).Take(limit)];
        }
    }

    internal static int Rank(string? level) => level?.ToUpperInvariant() switch
    {
        "VERBOSE" or "TRACE" => 0,
        "DEBUG" => 1,
        "WARNING" => 3,
        "ERROR" => 4,
        "FATAL" or "CRITICAL" => 5,
        "INFORMATION" => 2,
        _ => 0,
    };
}
