using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Admin.OnlineMetadata;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Covers;

namespace Opdsy.Server.Admin.Maintenance;

public sealed record HousekeepingResult(int AuditEvents, int AuthorPhotos, int CustomCovers);

public sealed partial class HousekeepingService(
    IServiceScopeFactory scopes,
    CustomCoverStore customCovers,
    IOptions<HousekeepingOptions> options,
    TimeProvider time,
    ILogger<HousekeepingService> logger) : BackgroundService
{
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan Interval = TimeSpan.FromDays(1);
    public static readonly TimeSpan FileGrace = TimeSpan.FromHours(1);
    private const int AuditBatch = 500;

    public async Task<HousekeepingResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var audit = await DeleteOldAuditEventsAsync(db, now - options.Value.AuditRetention, cancellationToken);
        var photos = await scope.ServiceProvider.GetRequiredService<ContributorMetadataService>()
            .DeleteUnusedPhotosAsync(now - FileGrace, cancellationToken);
        var identifiers = await db.Publications.AsNoTracking().Select(p => p.Identifier).ToListAsync(cancellationToken);
        var covers = customCovers.DeleteAllExcept(identifiers, now - FileGrace);
        var result = new HousekeepingResult(audit, photos, covers);
        if (audit + photos + covers > 0)
        {
            LogCleared(audit, photos, covers);
        }

        return result;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartDelay, time, stoppingToken);
            using var timer = new PeriodicTimer(Interval, time);
            do
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DbUpdateException or Microsoft.Data.Sqlite.SqliteException)
                {
                    LogFailed(ex);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown was requested, so stop quietly.
        }
    }

    private static async Task<int> DeleteOldAuditEventsAsync(OpdsyDbContext db, DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        long last = 0;
        var removed = 0;
        while (true)
        {
            var batch = await db.AuditEvents.AsNoTracking().Where(e => e.Id > last).OrderBy(e => e.Id)
                .Select(e => new { e.Id, e.OccurredAt })
                .Take(AuditBatch)
                .ToListAsync(cancellationToken);
            if (batch.Count == 0)
            {
                return removed;
            }

            last = batch[^1].Id;
            var expired = batch.Where(e => e.OccurredAt < cutoff).Select(e => e.Id).ToList();
            if (expired.Count > 0)
            {
                removed += await db.AuditEvents.Where(e => expired.Contains(e.Id)).ExecuteDeleteAsync(cancellationToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Housekeeping removed {AuditEvents} old audit events, {AuthorPhotos} unused author photos and {CustomCovers} unused custom covers")]
    private partial void LogCleared(int auditEvents, int authorPhotos, int customCovers);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Housekeeping failed; it will be retried tomorrow")]
    private partial void LogFailed(Exception exception);
}
