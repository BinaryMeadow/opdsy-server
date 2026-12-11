using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Admin.Settings;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Backups;
using Opdsy.Server.Library.Configuration;

namespace Opdsy.Server.Admin.Backups;

public sealed record BackupSummary(string Name, long Length, DateTimeOffset CreatedAt);

public sealed record BackupStatus(bool Enabled, int Retention, string Interval, DateTimeOffset? NextBackupAt, IReadOnlyList<BackupSummary> Backups, int? MaxAgeDays = null);

public sealed record BackupRetentionRequest(int? MaxAgeDays);

public sealed partial class BackupService(
    IOptions<BackupOptions> options,
    IOptions<LibraryOptions> library,
    AdminSettingsStore settings,
    TimeProvider time,
    ILogger<BackupService> logger) : IDisposable
{
    public const string MaxAgeKey = "backup.max-age-days";
    public const int MaxAgeDaysLimit = 3650;

    private readonly SemaphoreSlim gate = new(1, 1);

    public DateTimeOffset? NextBackupAt { get; set; }

    public string Directory => ResolveDirectory(options.Value.Directory, library.Value.ConfigDirectory);

    public static string ResolveDirectory(string? configured, string configDirectory) =>
        string.IsNullOrWhiteSpace(configured)
            ? Path.Join(configDirectory, BackupOptions.DefaultDirectoryName)
            : Path.GetFullPath(configured, configDirectory);

    public static bool IsValidMaxAge(int? days) => days is null or (>= 1 and <= MaxAgeDaysLimit);

    public void Dispose() => gate.Dispose();

    public IReadOnlyList<BackupFile> List() => DatabaseBackup.List(Directory);

    public async Task<int?> MaxAgeDaysAsync(CancellationToken cancellationToken) =>
        int.TryParse(await settings.GetStringAsync(MaxAgeKey, cancellationToken), NumberStyles.None, CultureInfo.InvariantCulture, out var days) && IsValidMaxAge(days)
            ? days
            : null;

    public async Task<BackupStatus> StatusAsync(CancellationToken cancellationToken)
    {
        var value = options.Value;
        return new BackupStatus(
            value.Enabled,
            value.Retention,
            value.Interval.ToString("c", CultureInfo.InvariantCulture),
            value.Enabled ? NextBackupAt : null,
            [.. List().Select(b => new BackupSummary(b.Name, b.Length, b.CreatedAt))],
            await MaxAgeDaysAsync(cancellationToken));
    }

    public BackupFile? Find(string name) =>
        DatabaseBackup.IsValidName(name) ? List().FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.Ordinal)) : null;

    public async Task<BackupFile> CreateAsync(CancellationToken cancellationToken)
    {
        var maxAge = await MaxAgeDaysAsync(cancellationToken);
        await gate.WaitAsync(cancellationToken);
        try
        {
            var backup = await DatabaseBackup.CreateAsync(
                DataServiceCollectionExtensions.DatabasePath(library.Value.ConfigDirectory), Directory, time.GetUtcNow(), cancellationToken);
            LogCreated(backup.Name, backup.Length);
            PruneLocked(maxAge);
            return backup;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<IReadOnlyList<string>> PruneAsync(CancellationToken cancellationToken)
    {
        var maxAge = await MaxAgeDaysAsync(cancellationToken);
        await gate.WaitAsync(cancellationToken);
        try
        {
            return PruneLocked(maxAge);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<IReadOnlyList<string>> SetMaxAgeDaysAsync(int? days, CancellationToken cancellationToken)
    {
        if (!IsValidMaxAge(days))
        {
            throw new ArgumentOutOfRangeException(nameof(days), days, $"The maximum age must be between 1 and {MaxAgeDaysLimit} days.");
        }

        await settings.SetStringAsync(MaxAgeKey, days?.ToString(CultureInfo.InvariantCulture), cancellationToken);
        return await PruneAsync(cancellationToken);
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

    private List<string> PruneLocked(int? maxAgeDays)
    {
        var olderThan = maxAgeDays is { } days ? time.GetUtcNow().AddDays(-days) : (DateTimeOffset?)null;
        var removed = DatabaseBackup.Prune(Directory, options.Value.Retention, olderThan);
        foreach (var name in removed)
        {
            LogPruned(name);
        }

        return [.. removed];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Database backup {Name} deleted by an administrator")]
    private partial void LogDeleted(string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database backup {Name} created ({Length} bytes)")]
    private partial void LogCreated(string name, long length);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database backup {Name} removed by the retention policy")]
    private partial void LogPruned(string name);
}
