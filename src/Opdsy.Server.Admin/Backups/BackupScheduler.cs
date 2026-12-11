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
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            LogDisabled();
            return;
        }

        var interval = options.Value.Interval;
        var last = backups.List().Select(b => (DateTimeOffset?)b.CreatedAt).FirstOrDefault() ?? time.GetUtcNow();
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var due = last + interval;
                backups.NextBackupAt = due;
                var wait = due - time.GetUtcNow();
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, time, stoppingToken);
                }

                last = await RunOnceAsync(stoppingToken);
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
}
