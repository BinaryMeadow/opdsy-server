using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Opdsy.Server.Data.Backups;

public sealed record BackupFile(string Name, string FullPath, long Length, DateTimeOffset CreatedAt);

public sealed record RestoreOutcome(string DatabasePath, string? PreviousDatabasePath);

public static partial class DatabaseBackup
{
    public const string FilePrefix = "opdsy-";
    public const string FileExtension = ".db";
    private const string StampFormat = "yyyyMMdd'T'HHmmss'Z'";
    private const string PartialSuffix = ".partial";
    private const string IntegrityCheck = "PRAGMA integrity_check;";
    private const string MigrationHistoryCheck = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsHistory';";
    private static readonly byte[] SqliteHeader = "SQLite format 3\0"u8.ToArray();
    private static readonly string[] DatabaseFiles = ["", "-wal", "-shm"];

    public static bool IsValidName(string? name) => name is not null && NamePattern().IsMatch(name);

    public static async Task<BackupFile> CreateAsync(string databasePath, string backupDirectory, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(databasePath);
        ArgumentException.ThrowIfNullOrEmpty(backupDirectory);
        if (!File.Exists(databasePath))
        {
            throw new FileNotFoundException("The database does not exist.", databasePath);
        }

        Directory.CreateDirectory(backupDirectory);
        var target = UniqueTarget(backupDirectory, now);
        var partial = target + PartialSuffix;
        File.Delete(partial);
        try
        {
            await using (var connection = Open(databasePath, SqliteOpenMode.ReadWrite))
            {
                await connection.OpenAsync(cancellationToken);
                await using var command = connection.CreateCommand();
                command.CommandText = "VACUUM INTO $target;";
                command.Parameters.AddWithValue("$target", partial);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            var problem = await VerifyAsync(partial, cancellationToken);
            if (problem is not null)
            {
                throw new InvalidDataException(problem);
            }

            File.Move(partial, target);
        }
        finally
        {
            File.Delete(partial);
        }

        return Describe(new FileInfo(target));
    }

    public static IReadOnlyList<BackupFile> List(string backupDirectory)
    {
        if (!Directory.Exists(backupDirectory))
        {
            return [];
        }

        return [.. new DirectoryInfo(backupDirectory).EnumerateFiles(FilePrefix + "*" + FileExtension)
            .Where(f => IsValidName(f.Name))
            .Select(Describe)
            .OrderByDescending(b => b.CreatedAt)
            .ThenByDescending(b => Sequence(b.Name))
            .ThenByDescending(b => b.Name, StringComparer.Ordinal)];
    }

    private static int Sequence(string name) =>
        NamePattern().Match(name).Groups["sequence"] is { Success: true } group ? int.Parse(group.Value, System.Globalization.CultureInfo.InvariantCulture) : 0;

    public static IReadOnlyList<string> Prune(string backupDirectory, int retain) => Prune(backupDirectory, retain, olderThan: null);

    // Removes backups beyond the newest `retain`, and any taken before `olderThan`. The newest backup is always kept.
    public static IReadOnlyList<string> Prune(string backupDirectory, int retain, DateTimeOffset? olderThan)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(retain, 1);
        var removed = new List<string>();
        var expired = List(backupDirectory).Select((backup, index) => (backup, index))
            .Where(item => item.index >= retain || (item.index > 0 && item.backup.CreatedAt < olderThan))
            .Select(item => item.backup);
        foreach (var backup in expired)
        {
            File.Delete(backup.FullPath);
            removed.Add(backup.Name);
        }

        return removed;
    }

    public static async Task<string?> VerifyAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return "The backup file does not exist.";
        }

        if (!await HasSqliteHeaderAsync(path, cancellationToken))
        {
            return "The file is not a SQLite database.";
        }

        try
        {
            await using var connection = Open(path, SqliteOpenMode.ReadOnly);
            await connection.OpenAsync(cancellationToken);
            var integrity = await ScalarAsync(connection, integrity: true, cancellationToken);
            if (!string.Equals(integrity, "ok", StringComparison.Ordinal))
            {
                return "The database failed its integrity check.";
            }

            var history = await ScalarAsync(connection, integrity: false, cancellationToken);
            return history == "1" ? null : "The database is not an OPDSy Server database.";
        }
        catch (SqliteException)
        {
            return "The file could not be read as a SQLite database.";
        }
    }

    public static async Task<RestoreOutcome> RestoreAsync(string backupPath, string databasePath, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(backupPath);
        ArgumentException.ThrowIfNullOrEmpty(databasePath);
        var problem = await VerifyAsync(backupPath, cancellationToken);
        if (problem is not null)
        {
            throw new InvalidDataException(problem);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        var partial = databasePath + PartialSuffix;
        File.Copy(backupPath, partial, overwrite: true);
        string? previous = null;
        if (File.Exists(databasePath))
        {
            previous = $"{databasePath}.before-restore-{now.UtcDateTime.ToString(StampFormat, CultureInfo.InvariantCulture)}";
            foreach (var suffix in DatabaseFiles.Where(suffix => File.Exists(databasePath + suffix)))
            {
                File.Move(databasePath + suffix, previous + suffix, overwrite: true);
            }
        }

        File.Move(partial, databasePath);
        return new RestoreOutcome(databasePath, previous);
    }

    private static string UniqueTarget(string directory, DateTimeOffset now)
    {
        var stamp = now.UtcDateTime.ToString(StampFormat, CultureInfo.InvariantCulture);
        var target = Path.Join(directory, FilePrefix + stamp + FileExtension);
        for (var attempt = 1; File.Exists(target); attempt++)
        {
            target = Path.Join(directory, $"{FilePrefix}{stamp}-{attempt.ToString(CultureInfo.InvariantCulture)}{FileExtension}");
        }

        return target;
    }

    private static BackupFile Describe(FileInfo file)
    {
        var match = NamePattern().Match(file.Name);
        var created = match.Success && DateTimeOffset.TryParseExact(match.Groups["stamp"].Value, StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero);
        return new BackupFile(file.Name, file.FullName, file.Length, created);
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode) =>
        new(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());

    private static async Task<string?> ScalarAsync(SqliteConnection connection, bool integrity, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        // Separate constant assignments let CA2100 see that no user input reaches the SQL.
        if (integrity)
        {
            command.CommandText = IntegrityCheck;
        }
        else
        {
            command.CommandText = MigrationHistoryCheck;
        }

        return Convert.ToString(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    private static async Task<bool> HasSqliteHeaderAsync(string path, CancellationToken cancellationToken)
    {
        var buffer = new byte[SqliteHeader.Length];
        await using var stream = File.OpenRead(path);
        var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        return read == buffer.Length && buffer.AsSpan().SequenceEqual(SqliteHeader);
    }

    [GeneratedRegex(@"^opdsy-(?<stamp>\d{8}T\d{6}Z)(-(?<sequence>\d{1,4}))?\.db$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();
}
