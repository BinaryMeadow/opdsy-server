using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Opdsy.Server.Data.Backups;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Data.Tests;

public sealed class DatabaseBackupTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("opdsy-backup-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string ConfigDirectory => Path.Join(directory.FullName, "config");

    private string BackupDirectory => Path.Join(directory.FullName, "backups");

    private string DatabasePath => DataServiceCollectionExtensions.DatabasePath(ConfigDirectory);

    [Fact]
    public async Task A_backup_is_a_verified_copy_named_by_its_time()
    {
        await InitialiseAsync(ConfigDirectory);
        await AddUserAsync(ConfigDirectory, "reader");

        var backup = await DatabaseBackup.CreateAsync(DatabasePath, BackupDirectory, Now, Token);
        var second = await DatabaseBackup.CreateAsync(DatabasePath, BackupDirectory, Now, Token);

        Assert.Equal("opdsy-20260304T050607Z.db", backup.Name);
        Assert.Equal("opdsy-20260304T050607Z-1.db", second.Name);
        Assert.Equal(Now, backup.CreatedAt);
        Assert.True(backup.Length > 0);
        Assert.Null(await DatabaseBackup.VerifyAsync(backup.FullPath, Token));
        Assert.Empty(Directory.GetFiles(BackupDirectory, "*.partial"));
        Assert.Equal(["reader"], await UserNamesAsync(backup.FullPath));
    }

    [Fact]
    public async Task A_backup_taken_while_the_database_is_written_is_consistent()
    {
        await InitialiseAsync(ConfigDirectory);
        using var stop = new CancellationTokenSource();
        var writer = Task.Run(async () =>
        {
            var index = 0;
            while (!stop.IsCancellationRequested)
            {
                await AddUserAsync(ConfigDirectory, $"user{index++}");
            }

            return index;
        }, Token);

        var backups = new List<BackupFile>();
        for (var i = 0; i < 5; i++)
        {
            backups.Add(await DatabaseBackup.CreateAsync(DatabasePath, BackupDirectory, Now.AddMinutes(i), Token));
        }

        await stop.CancelAsync();
        var written = await writer;

        Assert.True(written > 0);
        foreach (var backup in backups)
        {
            Assert.Null(await DatabaseBackup.VerifyAsync(backup.FullPath, Token));
        }
    }

    [Fact]
    public async Task Listing_is_newest_first_and_pruning_keeps_the_retention_count()
    {
        await InitialiseAsync(ConfigDirectory);
        for (var day = 0; day < 4; day++)
        {
            await DatabaseBackup.CreateAsync(DatabasePath, BackupDirectory, Now.AddDays(day), Token);
        }

        await File.WriteAllTextAsync(Path.Join(BackupDirectory, "notes.txt"), "keep", Token);
        await File.WriteAllTextAsync(Path.Join(BackupDirectory, "opdsy-latest.db"), "keep", Token);

        var removed = DatabaseBackup.Prune(BackupDirectory, 2);
        var remaining = DatabaseBackup.List(BackupDirectory);

        Assert.Equal(["opdsy-20260305T050607Z.db", "opdsy-20260304T050607Z.db"], removed);
        Assert.Equal(["opdsy-20260307T050607Z.db", "opdsy-20260306T050607Z.db"], remaining.Select(b => b.Name));
        Assert.True(File.Exists(Path.Join(BackupDirectory, "notes.txt")));
        Assert.True(File.Exists(Path.Join(BackupDirectory, "opdsy-latest.db")));
        Assert.Empty(DatabaseBackup.List(Path.Join(directory.FullName, "absent")));
        Assert.Throws<ArgumentOutOfRangeException>(() => DatabaseBackup.Prune(BackupDirectory, 0));
    }

    [Fact]
    public async Task Pruning_by_age_removes_old_backups_but_always_keeps_the_newest()
    {
        await InitialiseAsync(ConfigDirectory);
        for (var day = 0; day < 3; day++)
        {
            await DatabaseBackup.CreateAsync(DatabasePath, BackupDirectory, Now.AddDays(day), Token);
        }

        await File.WriteAllTextAsync(Path.Join(BackupDirectory, "opdsy-20000101.db"), "keep", Token);

        var removed = DatabaseBackup.Prune(BackupDirectory, 10, Now.AddDays(1));
        var everything = DatabaseBackup.Prune(BackupDirectory, 10, Now.AddDays(30));

        Assert.Equal(["opdsy-20260304T050607Z.db"], removed);
        Assert.Equal(["opdsy-20260305T050607Z.db"], everything);
        Assert.Equal(["opdsy-20260306T050607Z.db"], DatabaseBackup.List(BackupDirectory).Select(b => b.Name));
        Assert.True(File.Exists(Path.Join(BackupDirectory, "opdsy-20000101.db")));
    }

    [Theory]
    [InlineData("opdsy-20260304T050607Z.db", true)]
    [InlineData("opdsy-20260304T050607Z-12.db", true)]
    [InlineData("../opdsy-20260304T050607Z.db", false)]
    [InlineData("opdsy-20260304T050607Z.db.partial", false)]
    [InlineData("opdsy.db", false)]
    [InlineData(null, false)]
    public void Only_backup_file_names_are_accepted(string? name, bool valid) => Assert.Equal(valid, DatabaseBackup.IsValidName(name));

    [Fact]
    public async Task Verification_rejects_files_that_are_not_server_databases()
    {
        Directory.CreateDirectory(BackupDirectory);
        var text = Path.Join(BackupDirectory, "text.db");
        await File.WriteAllTextAsync(text, "not a database at all", Token);
        var foreign = Path.Join(BackupDirectory, "foreign.db");
        await using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = foreign, Pooling = false }.ToString()))
        {
            await connection.OpenAsync(Token);
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE Things (Id INTEGER);";
            await command.ExecuteNonQueryAsync(Token);
        }

        Assert.NotNull(await DatabaseBackup.VerifyAsync(Path.Join(BackupDirectory, "absent.db"), Token));
        Assert.NotNull(await DatabaseBackup.VerifyAsync(text, Token));
        Assert.NotNull(await DatabaseBackup.VerifyAsync(foreign, Token));
        await Assert.ThrowsAsync<InvalidDataException>(() => DatabaseBackup.RestoreAsync(foreign, DatabasePath, Now, Token));
        await Assert.ThrowsAsync<FileNotFoundException>(() => DatabaseBackup.CreateAsync(DatabasePath, BackupDirectory, Now, Token));
    }

    [Fact]
    public async Task Restoring_replaces_the_database_and_keeps_the_previous_one()
    {
        await InitialiseAsync(ConfigDirectory);
        await AddUserAsync(ConfigDirectory, "before");
        var backup = await DatabaseBackup.CreateAsync(DatabasePath, BackupDirectory, Now, Token);
        await AddUserAsync(ConfigDirectory, "after");
        ClearPool(ConfigDirectory);

        var outcome = await DatabaseBackup.RestoreAsync(backup.FullPath, DatabasePath, Now.AddHours(1), Token);

        Assert.Equal(DatabasePath, outcome.DatabasePath);
        Assert.NotNull(outcome.PreviousDatabasePath);
        Assert.EndsWith(".before-restore-20260304T060607Z", outcome.PreviousDatabasePath, StringComparison.Ordinal);
        Assert.Equal(["before"], await UserNamesAsync(DatabasePath));
        Assert.Equal(["after", "before"], await UserNamesAsync(outcome.PreviousDatabasePath!));
        Assert.False(File.Exists(DatabasePath + "-wal"));
    }

    [Fact]
    public async Task Restoring_into_a_fresh_directory_creates_the_database()
    {
        await InitialiseAsync(ConfigDirectory);
        await AddUserAsync(ConfigDirectory, "reader");
        var backup = await DatabaseBackup.CreateAsync(DatabasePath, BackupDirectory, Now, Token);
        var fresh = Path.Join(directory.FullName, "fresh");

        var outcome = await DatabaseBackup.RestoreAsync(backup.FullPath, DataServiceCollectionExtensions.DatabasePath(fresh), Now, Token);
        await InitialiseAsync(fresh);

        Assert.Null(outcome.PreviousDatabasePath);
        Assert.Equal(["reader"], await UserNamesAsync(DataServiceCollectionExtensions.DatabasePath(fresh)));
        ClearPool(fresh);
    }

    public void Dispose()
    {
        ClearPool(ConfigDirectory);
        SqliteConnection.ClearAllPools();
        directory.Delete(recursive: true);
    }

    private static void ClearPool(string configDirectory)
    {
        using var connection = new SqliteConnection(DataServiceCollectionExtensions.BuildConnectionString(configDirectory));
        SqliteConnection.ClearPool(connection);
    }

    private static OpdsyDbContext CreateContext(string configDirectory) =>
        new(new DbContextOptionsBuilder<OpdsyDbContext>().UseSqlite(DataServiceCollectionExtensions.BuildConnectionString(configDirectory)).Options);

    private static async Task InitialiseAsync(string configDirectory)
    {
        Directory.CreateDirectory(configDirectory);
        await using var db = CreateContext(configDirectory);
        await new DatabaseInitialiser(db, TimeProvider.System, NullLogger<DatabaseInitialiser>.Instance).InitialiseAsync(Token);
    }

    private static async Task AddUserAsync(string configDirectory, string name)
    {
        await using var db = CreateContext(configDirectory);
        db.Users.Add(new User { UserName = name, PasswordHash = "x", CreatedAt = Now });
        await db.SaveChangesAsync(Token);
    }

    private static async Task<List<string>> UserNamesAsync(string databasePath)
    {
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT UserName FROM Users ORDER BY UserName;";
        var names = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
