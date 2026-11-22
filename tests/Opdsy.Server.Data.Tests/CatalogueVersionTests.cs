using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Data.Tests;

public sealed class CatalogueVersionTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("opdsy-version-");
    private readonly ServiceProvider services;

    public CatalogueVersionTests()
    {
        var collection = new ServiceCollection();
        collection.AddOpdsyData(_ => directory.FullName);
        services = collection.BuildServiceProvider();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Catalogue_writes_bump_the_catalogue_version_only()
    {
        await InitialiseAsync();
        var version = services.GetRequiredService<CatalogueVersion>();
        var (catalogue, progress) = (version.Catalogue, version.Progress);

        await WriteAsync(db => db.Libraries.Add(new Library { Name = "Fiction", RootPath = "fiction", CreatedAt = DateTimeOffset.UnixEpoch }));

        Assert.True(version.Catalogue > catalogue);
        Assert.Equal(progress, version.Progress);
    }

    [Fact]
    public async Task Progress_and_housekeeping_writes_leave_the_catalogue_version_alone()
    {
        await InitialiseAsync();
        await WriteAsync(db =>
        {
            var library = new Library { Name = "Fiction", RootPath = "fiction", CreatedAt = DateTimeOffset.UnixEpoch };
            var publication = new Publication { Identifier = "urn:uuid:00000000-0000-0000-0000-000000000001", Title = "Book", Added = DateTimeOffset.UnixEpoch, Modified = DateTimeOffset.UnixEpoch };
            db.Users.Add(new User { UserName = "reader", PasswordHash = "x", CreatedAt = DateTimeOffset.UnixEpoch });
            db.LibraryFiles.Add(new LibraryFile { Library = library, Publication = publication, RelativePath = "a.epub", MediaType = "application/epub+zip", Length = 1, LastModified = DateTimeOffset.UnixEpoch });
        });
        var version = services.GetRequiredService<CatalogueVersion>();
        var (catalogue, progress) = (version.Catalogue, version.Progress);

        await WriteAsync(async db =>
        {
            var user = await db.Users.SingleAsync(Token);
            var publication = await db.Publications.SingleAsync(Token);
            db.ReadingProgress.Add(new ReadingProgress { UserId = user.Id, PublicationId = publication.Id, Progression = 0.5, Modified = DateTimeOffset.UnixEpoch, UpdatedAt = DateTimeOffset.UnixEpoch });
            db.Settings.Add(new Setting { Key = "example", Value = "1" });
            var file = await db.LibraryFiles.SingleAsync(Token);
            file.LastSeenScanId = 7;
        });

        Assert.Equal(catalogue, version.Catalogue);
        Assert.True(version.Progress > progress);
    }

    [Fact]
    public async Task Scan_writes_bump_the_scan_version_only()
    {
        await InitialiseAsync();
        await WriteAsync(db => db.Libraries.Add(new Library { Name = "Fiction", RootPath = "fiction", CreatedAt = DateTimeOffset.UnixEpoch }));
        var version = services.GetRequiredService<CatalogueVersion>();
        var (catalogue, progress, scans) = (version.Catalogue, version.Progress, version.Scans);

        await WriteAsync(async db =>
        {
            var library = await db.Libraries.SingleAsync(Token);
            db.LibraryScans.Add(new LibraryScan { LibraryId = library.Id, StartedAt = DateTimeOffset.UnixEpoch, CompletedAt = DateTimeOffset.UnixEpoch });
        });

        Assert.Equal((catalogue, progress), (version.Catalogue, version.Progress));
        Assert.True(version.Scans > scans);
    }

    public void Dispose()
    {
        services.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        directory.Delete(recursive: true);
    }

    private async Task InitialiseAsync()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        await new DatabaseInitialiser(db, TimeProvider.System, NullLogger<DatabaseInitialiser>.Instance).InitialiseAsync(Token);
    }

    private Task WriteAsync(Action<OpdsyDbContext> write) => WriteAsync(db =>
    {
        write(db);
        return Task.CompletedTask;
    });

    private async Task WriteAsync(Func<OpdsyDbContext, Task> write)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        await write(db);
        await db.SaveChangesAsync(Token);
    }
}
