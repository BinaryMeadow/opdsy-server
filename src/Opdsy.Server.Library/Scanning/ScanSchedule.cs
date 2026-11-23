using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Configuration;

namespace Opdsy.Server.Library.Scanning;

public sealed record ScanScheduleSnapshot(bool WatcherEnabled, TimeSpan? ReconciliationInterval, TimeSpan IncomingInterval);

public sealed class ScanSchedule(IServiceScopeFactory scopes, IOptions<LibraryOptions> options)
{
    public const string WatcherKey = "scanning.watcher-enabled";
    public const string IntervalKey = "scanning.reconciliation-interval";
    public const string IncomingKey = "scanning.incoming-interval";
    public const string Never = "never";
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MaximumInterval = TimeSpan.FromDays(30);
    public static readonly TimeSpan MinimumIncomingInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan MaximumIncomingInterval = TimeSpan.FromDays(1);

    private readonly Lock gate = new();
    private ScanScheduleSnapshot? current;

    public event EventHandler<ScanScheduleSnapshot>? Changed;

    public event EventHandler<TimeSpan>? IncomingChanged;

    public ScanScheduleSnapshot Defaults => new(
        options.Value.Scanning.WatcherEnabled,
        options.Value.Scanning.ReconciliationInterval,
        options.Value.Scanning.IncomingInterval);

    public ScanScheduleSnapshot Current
    {
        get
        {
            lock (gate)
            {
                return current ?? Defaults;
            }
        }
    }

    public static bool IsValidInterval(TimeSpan interval) => interval >= MinimumInterval && interval <= MaximumInterval;

    public static string Format(TimeSpan? interval) =>
        interval is { } value ? value.ToString("c", CultureInfo.InvariantCulture) : Never;

    public static bool TryParse(string? text, out TimeSpan? interval)
    {
        interval = null;
        if (string.Equals(text?.Trim(), Never, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var parsed) && IsValidInterval(parsed))
        {
            interval = parsed;
            return true;
        }

        return false;
    }

    public static bool TryParseIncoming(string? text, out TimeSpan interval)
    {
        interval = default;
        if (TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var parsed)
            && parsed >= MinimumIncomingInterval
            && parsed <= MaximumIncomingInterval)
        {
            interval = parsed;
            return true;
        }

        return false;
    }

    public async Task<ScanScheduleSnapshot> LoadAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var rows = await db.Settings.AsNoTracking()
            .Where(s => s.Key == WatcherKey || s.Key == IntervalKey || s.Key == IncomingKey)
            .ToDictionaryAsync(s => s.Key, s => s.Value, cancellationToken);
        var defaults = Defaults;
        var watcher = bool.TryParse(rows.GetValueOrDefault(WatcherKey), out var enabled) ? enabled : defaults.WatcherEnabled;
        var interval = rows.TryGetValue(IntervalKey, out var text) && TryParse(text, out var parsed) ? parsed : defaults.ReconciliationInterval;
        var incoming = rows.TryGetValue(IncomingKey, out var incomingText) && TryParseIncoming(incomingText, out var parsedIncoming)
            ? parsedIncoming
            : defaults.IncomingInterval;
        var snapshot = new ScanScheduleSnapshot(watcher, interval, incoming);
        lock (gate)
        {
            current = snapshot;
        }

        return snapshot;
    }

    public async Task<ScanScheduleSnapshot> UpdateAsync(
        bool? watcherEnabled,
        string? reconciliationInterval,
        CancellationToken cancellationToken,
        string? incomingInterval = null)
    {
        var before = Current;
        TimeSpan? interval = before.ReconciliationInterval;
        if (reconciliationInterval is not null && !TryParse(reconciliationInterval, out interval))
        {
            throw new ArgumentOutOfRangeException(nameof(reconciliationInterval), "The full rescan interval must be between 15 minutes and 30 days, or never.");
        }

        var incoming = before.IncomingInterval;
        if (incomingInterval is not null && !TryParseIncoming(incomingInterval, out incoming))
        {
            throw new ArgumentOutOfRangeException(nameof(incomingInterval), "The incoming folder interval must be between 5 seconds and 1 day.");
        }

        var after = new ScanScheduleSnapshot(watcherEnabled ?? before.WatcherEnabled, interval, incoming);
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
            if (watcherEnabled is { } watcher)
            {
                await UpsertAsync(db, WatcherKey, watcher ? "true" : "false", cancellationToken);
            }

            if (reconciliationInterval is not null)
            {
                await UpsertAsync(db, IntervalKey, Format(interval), cancellationToken);
            }

            if (incomingInterval is not null)
            {
                await UpsertAsync(db, IncomingKey, Format(incoming), cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        lock (gate)
        {
            current = after;
        }

        if (after.WatcherEnabled != before.WatcherEnabled || after.ReconciliationInterval != before.ReconciliationInterval)
        {
            Changed?.Invoke(this, after);
        }

        if (after.IncomingInterval != before.IncomingInterval)
        {
            IncomingChanged?.Invoke(this, after.IncomingInterval);
        }

        return after;
    }

    private static async Task UpsertAsync(OpdsyDbContext db, string key, string value, CancellationToken cancellationToken)
    {
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (row is null)
        {
            db.Settings.Add(new Setting { Key = key, Value = value });
        }
        else
        {
            row.Value = value;
        }
    }
}
