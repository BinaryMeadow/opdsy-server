using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;

namespace Opdsy.Server.Data.Tests;

public sealed class DatabaseInitialiserTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("opdsy-data-");

    [Fact]
    public async Task Fresh_database_is_created_in_wal_mode_with_schema()
    {
        var backup = await InitialiseAsync();

        await using var db = CreateContext();
        var mode = await ScalarAsync(db, c => c.CommandText = "PRAGMA journal_mode;");
        var tables = await ScalarAsync(db, c => c.CommandText = "SELECT group_concat(name) FROM sqlite_master WHERE type = 'table';");

        Assert.Null(backup);
        Assert.Equal("wal", mode);
        foreach (var table in new[] { "Libraries", "LibraryFiles", "Publications", "Contributors", "Series", "Tags", "PublicationTag", "Images", "Users", "Settings" })
        {
            Assert.Contains(table, tables.Split(','));
        }
    }

    [Fact]
    public async Task Second_start_is_a_no_op()
    {
        await InitialiseAsync();
        var backup = await InitialiseAsync();

        Assert.Null(backup);
        Assert.Empty(directory.GetFiles("*.bak"));
    }

    [Fact]
    public async Task Pending_migration_on_existing_database_takes_a_copy_first()
    {
        await using (var connection = new SqliteConnection(DataServiceCollectionExtensions.BuildConnectionString(directory.FullName)))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE "__EFMigrationsHistory" ("MigrationId" TEXT PRIMARY KEY, "ProductVersion" TEXT NOT NULL);
                INSERT INTO "__EFMigrationsHistory" VALUES ('00000000000000_Earlier', '10.0.0');
                """;
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var older = Enumerable.Range(1, 4).Select(i => Path.Join(directory.FullName, $"opdsy.db.pre-Old{i}-2026010{i}000000.bak")).ToList();
        foreach (var (file, age) in older.Select((f, i) => (f, 10 - i)))
        {
            await File.WriteAllTextAsync(file, "old", TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-age));
        }

        var unrelated = Path.Join(directory.FullName, "other.db.pre-Old-20260101000000.bak");
        await File.WriteAllTextAsync(unrelated, "keep", TestContext.Current.CancellationToken);

        var backup = await InitialiseAsync();

        Assert.NotNull(backup);
        Assert.True(File.Exists(backup));
        Assert.Contains("InitialSchema", backup, StringComparison.Ordinal);
        Assert.Equal(DatabaseInitialiser.KeptMigrationBackups, directory.GetFiles("opdsy.db.pre-*.bak").Length);
        Assert.Equal([false, false, true, true], older.Select(File.Exists));
        Assert.True(File.Exists(unrelated));
    }

    [Fact]
    public async Task Upgrading_an_existing_database_populates_the_search_index()
    {
        var token = TestContext.Current.CancellationToken;
        await using (var db = CreateContext())
        {
            await db.GetService<IMigrator>().MigrateAsync("20261011122146_FormatsAndMetadata", token);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO Publications (Identifier, Title, SortTitle, Description, Modified, Added)
                VALUES ('urn:uuid:old', 'Café Society', 'Café Society', '<p>Old &amp; loved</p>', '2025-03-04 05:06:07+00:00', '2025-03-04 05:06:07+00:00')
                """, token);
        }

        await InitialiseAsync();

        await using var after = CreateContext();
        var match = await ScalarAsync(after, c => c.CommandText = "SELECT group_concat(rowid) FROM PublicationSearch WHERE PublicationSearch MATCH '\"cafe\" AND \"loved\"';");
        var version = await ScalarAsync(after, c => c.CommandText = "SELECT Value FROM Settings WHERE Key = 'search-index-version';");
        Assert.Equal("1", match);
        Assert.Equal("1", version);

        await after.Database.ExecuteSqlAsync($"DELETE FROM Publications", token);
        Assert.Equal("0", await ScalarAsync(after, c => c.CommandText = "SELECT COUNT(*) FROM PublicationSearch;"));
    }

    [Fact]
    public async Task Upgrading_converts_stored_progress_timestamps_and_finished_flags()
    {
        var token = TestContext.Current.CancellationToken;
        await using (var db = CreateContext())
        {
            await db.GetService<IMigrator>().MigrateAsync("20261011151948_AudiobookTracks", token);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO Users (UserName, PasswordHash, IsAdmin, IsDisabled, CreatedAt) VALUES ('reader', 'x', 0, 0, '2025-03-04 05:06:07+00:00');
                INSERT INTO Publications (Identifier, Title, SortTitle, Modified, Added) VALUES ('urn:uuid:a', 'A', 'A', '2025-03-04 05:06:07+00:00', '2025-03-04 05:06:07+00:00');
                INSERT INTO Publications (Identifier, Title, SortTitle, Modified, Added) VALUES ('urn:uuid:b', 'B', 'B', '2025-03-04 05:06:07+00:00', '2025-03-04 05:06:07+00:00');
                INSERT INTO ReadingProgress (UserId, PublicationId, Progression, Modified, UpdatedAt) VALUES (1, 1, 1, '2025-03-04 05:06:07+00:00', '2025-03-04 05:06:07+00:00');
                INSERT INTO ReadingProgress (UserId, PublicationId, Progression, Modified, UpdatedAt) VALUES (1, 2, 0.5, '2025-03-04 05:06:07+00:00', '2025-03-04 05:06:07+00:00');
                """, token);
        }

        await InitialiseAsync();

        await using (var after = CreateContext())
        {
            var rows = await after.ReadingProgress.AsNoTracking().OrderBy(r => r.PublicationId).ToListAsync(token);
            Assert.All(rows, r => Assert.Equal(new DateTimeOffset(2025, 3, 4, 5, 6, 7, TimeSpan.Zero), r.Modified));
            Assert.Equal([true, false], rows.Select(r => r.IsFinished));
            await after.GetService<IMigrator>().MigrateAsync("20261011151948_AudiobookTracks", token);
            Assert.Equal("2025-03-04 05:06:07+00:00", await ScalarAsync(after, c => c.CommandText = "SELECT Modified FROM ReadingProgress WHERE PublicationId = 1;"));
        }
    }

    [Fact]
    public async Task Upgrading_gives_existing_collections_to_their_creator_or_the_first_admin()
    {
        var token = TestContext.Current.CancellationToken;
        await using (var db = CreateContext())
        {
            await db.GetService<IMigrator>().MigrateAsync("20261129182330_MetadataMatch", token);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO Users (UserName, PasswordHash, IsAdmin, IsDisabled, CreatedAt) VALUES ('reader', 'x', 0, 0, '2025-03-04 05:06:07+00:00');
                INSERT INTO Users (UserName, PasswordHash, IsAdmin, IsDisabled, CreatedAt) VALUES ('first', 'x', 1, 0, '2025-03-04 05:06:07+00:00');
                INSERT INTO Users (UserName, PasswordHash, IsAdmin, IsDisabled, CreatedAt) VALUES ('curator', 'x', 1, 0, '2025-03-04 05:06:07+00:00');
                INSERT INTO Publications (Identifier, Title, SortTitle, Modified, Added) VALUES ('urn:uuid:a', 'A', 'A', '2025-03-04 05:06:07+00:00', '2025-03-04 05:06:07+00:00');
                INSERT INTO Collections (Name, CreatedAt, UpdatedAt) VALUES ('Picks', '2025-03-04 05:06:07+00:00', '2025-03-04 05:06:07+00:00');
                INSERT INTO Collections (Name, CreatedAt, UpdatedAt) VALUES ('Orphans', '2025-03-04 05:06:07+00:00', '2025-03-04 05:06:07+00:00');
                INSERT INTO CollectionItems (CollectionId, PublicationId, Position) VALUES (1, 1, 0);
                INSERT INTO AuditEvents (OccurredAt, Type, UserId, Detail) VALUES ('2025-03-04 05:06:07+00:00', 'collection.created', 3, 'Created collection 1 ''Picks''.');
                INSERT INTO AuditEvents (OccurredAt, Type, UserId, Detail) VALUES ('2025-03-04 05:06:07+00:00', 'collection.created', 1, 'Created collection 12 ''Other''.');
                """, token);
        }

        await InitialiseAsync();

        await using var after = CreateContext();
        var collections = await after.Collections.AsNoTracking().Include(c => c.Items).OrderBy(c => c.Id).ToListAsync(token);
        Assert.Equal([3, 2], collections.Select(c => c.OwnerUserId));
        Assert.All(collections, c => Assert.NotEqual(Guid.Empty, c.Uid));
        Assert.NotEqual(collections[0].Uid, collections[1].Uid);
        Assert.All(collections, c => Assert.Null(c.DeletedAt));
        Assert.Equal(new DateTimeOffset(2025, 3, 4, 5, 6, 7, TimeSpan.Zero), Assert.Single(collections[0].Items).AddedAt);
    }

    public void Dispose()
    {
        using (var connection = new SqliteConnection(DataServiceCollectionExtensions.BuildConnectionString(directory.FullName)))
        {
            SqliteConnection.ClearPool(connection);
        }

        directory.Delete(recursive: true);
    }

    private OpdsyDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<OpdsyDbContext>()
            .UseSqlite(DataServiceCollectionExtensions.BuildConnectionString(directory.FullName))
            .Options);

    private async Task<string?> InitialiseAsync()
    {
        await using var db = CreateContext();
        var initialiser = new DatabaseInitialiser(db, TimeProvider.System, NullLogger<DatabaseInitialiser>.Instance);
        return await initialiser.InitialiseAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<string> ScalarAsync(OpdsyDbContext db, Action<System.Data.Common.DbCommand> configure)
    {
        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        configure(command);
        return Convert.ToString(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }
}
