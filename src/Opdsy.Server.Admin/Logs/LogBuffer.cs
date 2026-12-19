namespace Opdsy.Server.Admin.Logs;

public sealed record LogEntry(long Id, DateTimeOffset Timestamp, string Level, string? Category, string Message, string? Exception);

public sealed class LogBuffer
{
    public const int DefaultCapacity = 1000;
    public const int MinCapacity = 100;
    public const int MaxCapacity = 10000;
    private readonly Lock gate = new();
    private readonly Queue<LogEntry> entries = new();
    private long sequence;
    private int capacity = DefaultCapacity;

    public int Capacity
    {
        get
        {
            lock (gate)
            {
                return capacity;
            }
        }
    }

    public static bool IsValidCapacity(int value) => value is >= MinCapacity and <= MaxCapacity;

    public void Resize(int value)
    {
        if (!IsValidCapacity(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, $"The log size must be between {MinCapacity} and {MaxCapacity} messages.");
        }

        lock (gate)
        {
            capacity = value;
            Trim();
        }
    }

    public void Add(DateTimeOffset timestamp, string level, string? category, string message, string? exception)
    {
        lock (gate)
        {
            entries.Enqueue(new LogEntry(++sequence, timestamp, level, category, message, exception));
            Trim();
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

    private void Trim()
    {
        while (entries.Count > capacity)
        {
            entries.Dequeue();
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
