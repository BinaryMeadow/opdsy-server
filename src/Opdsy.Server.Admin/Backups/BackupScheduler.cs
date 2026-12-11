using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Opdsy.Server.Admin.Backups;

public sealed partial class BackupScheduler(
    BackupService backups,
    IOptions<BackupOptions> options,
    TimeProvider time,
    ILogger<BackupScheduler> logger) : BackgroundService
{
    public static readonly TimeSpan PruneInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var enabled = options.Value.Enabled;
        if (!enabled)
        {
            LogDisabled();
        }

        var interval = options.Value.Interval;
        var due = (backups.List().Select(b => (DateTimeOffset?)b.CreatedAt).FirstOrDefault() ?? time.GetUtcNow()) + interval;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                if (enabled)
                {
                    backups.NextBackupAt = due;
                }

                await PruneAsync(stoppingToken);
                var now = time.GetUtcNow();
                var wake = enabled && due < now + PruneInterval ? due : now + PruneInterval;
                if (wake > now)
                {
                    await Task.Delay(wake - now, time, stoppingToken);
                }

                if (enabled && time.GetUtcNow() >= due)
                {
                    due = await RunOnceAsync(stoppingToken) + interval;
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown was requested, so stop quietly.
        }
        finally
        {
            backups.NextBackupAt = null;
        }
    }

    private async Task PruneAsync(CancellationToken stoppingToken)
    {
        try
        {
            await backups.PruneAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            LogPruneFailed(ex);
        }
    }

    private async Task<DateTimeOffset> RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await backups.CreateAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            LogFailed(ex);
        }

        return time.GetUtcNow();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Automatic database backups are disabled")]
    private partial void LogDisabled();

    [LoggerMessage(Level = LogLevel.Error, Message = "The automatic database backup failed; it will be retried at the next interval")]
    private partial void LogFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Old database backups could not be removed; this will be retried within the hour")]
    private partial void LogPruneFailed(Exception exception);
}
