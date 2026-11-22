using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Backups;
using Opdsy.Server.Library.Configuration;

namespace Opdsy.Server.Admin.Backups;

public sealed record BackupSummary(string Name, long Length, DateTimeOffset CreatedAt);

public sealed record BackupStatus(bool Enabled, int Retention, string Interval, DateTimeOffset? NextBackupAt, IReadOnlyList<BackupSummary> Backups);

public sealed partial class BackupService(
    IOptions<BackupOptions> options,
    IOptions<LibraryOptions> library,
    TimeProvider time,
    ILogger<BackupService> logger) : IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public DateTimeOffset? NextBackupAt { get; set; }

    public string Directory => ResolveDirectory(options.Value.Directory, library.Value.ConfigDirectory);

    public static string ResolveDirectory(string? configured, string configDirectory) =>
        string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(configDirectory, BackupOptions.DefaultDirectoryName)
            : Path.GetFullPath(configured, configDirectory);

    public void Dispose() => gate.Dispose();

    public IReadOnlyList<BackupFile> List() => DatabaseBackup.List(Directory);

    public BackupStatus Status()
    {
        var value = options.Value;
        return new BackupStatus(
            value.Enabled,
            value.Retention,
            value.Interval.ToString("c", System.Globalization.CultureInfo.InvariantCulture),
            value.Enabled ? NextBackupAt : null,
            [.. List().Select(b => new BackupSummary(b.Name, b.Length, b.CreatedAt))]);
    }

    public BackupFile? Find(string name) =>
        DatabaseBackup.IsValidName(name) ? List().FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.Ordinal)) : null;

    public async Task<BackupFile> CreateAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var backup = await DatabaseBackup.CreateAsync(
                DataServiceCollectionExtensions.DatabasePath(library.Value.ConfigDirectory), Directory, time.GetUtcNow(), cancellationToken);
            LogCreated(backup.Name, backup.Length);
            foreach (var removed in DatabaseBackup.Prune(Directory, options.Value.Retention))
            {
                LogPruned(removed);
            }

            return backup;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<bool> DeleteAsync(string name, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (Find(name) is not { } backup)
            {
                return false;
            }

            File.Delete(backup.FullPath);
            LogDeleted(backup.Name);
            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Database backup {Name} deleted by an administrator")]
    private partial void LogDeleted(string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database backup {Name} created ({Length} bytes)")]
    private partial void LogCreated(string name, long length);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database backup {Name} removed by the retention policy")]
    private partial void LogPruned(string name);
}
