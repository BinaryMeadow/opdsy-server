using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Opdsy.Server.Admin.Settings;
using Opdsy.Server.Data;

namespace Opdsy.Server.Admin.Maintenance;

public sealed record AuditRetentionStatus(int? MaxAgeDays, int DefaultDays, int EffectiveDays);

public sealed record AuditRetentionRequest(int? MaxAgeDays);

public sealed record AuditRetentionPreview(int Count);

public sealed class AuditRetentionService(
    IServiceScopeFactory scopes,
    AdminSettingsStore settings,
    IOptions<HousekeepingOptions> options,
    TimeProvider time)
{
    public const string MaxAgeKey = "audit.max-age-days";
    public const int MinDays = 7;
    public const int MaxDays = 3650;
    private const int Batch = 500;

    public static bool IsValidMaxAge(int? days) => days is null or (>= MinDays and <= MaxDays);

    public async Task<int?> MaxAgeDaysAsync(CancellationToken cancellationToken) =>
        int.TryParse(await settings.GetStringAsync(MaxAgeKey, cancellationToken), NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days is >= MinDays and <= MaxDays
            ? days
            : null;

    public async Task<TimeSpan> RetentionAsync(CancellationToken cancellationToken) =>
        await MaxAgeDaysAsync(cancellationToken) is { } days ? TimeSpan.FromDays(days) : options.Value.AuditRetention;

    public async Task<AuditRetentionStatus> StatusAsync(CancellationToken cancellationToken)
    {
        var stored = await MaxAgeDaysAsync(cancellationToken);
        var defaultDays = (int)Math.Round(options.Value.AuditRetention.TotalDays);
        return new AuditRetentionStatus(stored, defaultDays, stored ?? defaultDays);
    }

    public Task<int> CountExpiredAsync(int days, CancellationToken cancellationToken) =>
        ScanAsync(time.GetUtcNow().AddDays(-days), delete: false, cancellationToken);

    public async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken) =>
        await ScanAsync(time.GetUtcNow() - await RetentionAsync(cancellationToken), delete: true, cancellationToken);

    public async Task<int> SetMaxAgeDaysAsync(int? days, CancellationToken cancellationToken)
    {
        if (!IsValidMaxAge(days))
        {
            throw new ArgumentOutOfRangeException(nameof(days), days, $"The maximum age must be between {MinDays} and {MaxDays} days.");
        }

        await settings.SetStringAsync(MaxAgeKey, days?.ToString(CultureInfo.InvariantCulture), cancellationToken);
        return await DeleteExpiredAsync(cancellationToken);
    }

    // SQLite cannot compare DateTimeOffset values in SQL, so events are read in id order and filtered in memory.
    private async Task<int> ScanAsync(DateTimeOffset cutoff, bool delete, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        long last = 0;
        var total = 0;
        while (true)
        {
            var batch = await db.AuditEvents.AsNoTracking().Where(e => e.Id > last).OrderBy(e => e.Id)
                .Select(e => new { e.Id, e.OccurredAt })
                .Take(Batch)
                .ToListAsync(cancellationToken);
            if (batch.Count == 0)
            {
                return total;
            }

            last = batch[^1].Id;
            var expired = batch.Where(e => e.OccurredAt < cutoff).Select(e => e.Id).ToList();
            if (expired.Count == 0)
            {
                continue;
            }

            total += delete
                ? await db.AuditEvents.Where(e => expired.Contains(e.Id)).ExecuteDeleteAsync(cancellationToken)
                : expired.Count;
        }
    }
}
