using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Data.Search;

namespace Opdsy.Server.Data;

public sealed partial class DatabaseInitialiser(
    OpdsyDbContext db,
    TimeProvider timeProvider,
    ILogger<DatabaseInitialiser> logger)
{
    public const int KeptMigrationBackups = 3;

    public async Task<string?> InitialiseAsync(CancellationToken cancellationToken)
    {
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        string? backupPath = null;

        if (pending.Count > 0 && await HasAppliedMigrationsAsync(cancellationToken))
        {
            backupPath = await BackupAsync(pending[0], cancellationToken);
            LogBackupCreated(backupPath);
        }

        if (pending.Count > 0)
        {
            LogApplyingMigrations(pending.Count);
            await db.Database.MigrateAsync(cancellationToken);
        }

        if (!await SearchIndex.IsCurrentAsync(db, cancellationToken))
        {
            LogRebuildingSearchIndex();
            await SearchIndex.RebuildAsync(db, cancellationToken);
        }

        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
        PruneMigrationBackups();
        return backupPath;
    }

    private async Task<bool> HasAppliedMigrationsAsync(CancellationToken cancellationToken) =>
        (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Any();

    private async Task<string> BackupAsync(string nextMigration, CancellationToken cancellationToken)
    {
        var source = new SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource;
        var stamp = timeProvider.GetUtcNow().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var target = $"{source}.pre-{nextMigration}-{stamp}.bak";
        await db.Database.ExecuteSqlAsync($"VACUUM INTO {target}", cancellationToken);
        return target;
    }

    private void PruneMigrationBackups()
    {
        var source = Path.GetFullPath(new SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource);
        var directory = Path.GetDirectoryName(source)!;
        var stale = new DirectoryInfo(directory).EnumerateFiles($"{Path.GetFileName(source)}.pre-*.bak")
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ThenByDescending(f => f.Name, StringComparer.Ordinal)
            .Skip(KeptMigrationBackups);
        foreach (var file in stale)
        {
            try
            {
                file.Delete();
                LogBackupRemoved(file.FullName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogBackupRemoveFailed(file.FullName, ex.Message);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed old pre-migration backup {BackupPath}")]
    private partial void LogBackupRemoved(string backupPath);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove old pre-migration backup {BackupPath}: {Reason}")]
    private partial void LogBackupRemoveFailed(string backupPath, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database backed up to {BackupPath} before migrating")]
    private partial void LogBackupCreated(string backupPath);

    [LoggerMessage(Level = LogLevel.Information, Message = "Rebuilding the publication search index")]
    private partial void LogRebuildingSearchIndex();

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying {Count} database migrations")]
    private partial void LogApplyingMigrations(int count);
}
