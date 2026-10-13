using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Metadata;
using Opdsy.Server.Metadata.Epub;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class LibraryHarness : IAsyncDisposable
{
    private readonly TestDirectory directory;

    private LibraryHarness(TestDirectory directory, ServiceProvider services, ManualTimeProvider clock)
    {
        this.directory = directory;
        Services = services;
        Clock = clock;
    }

    public ServiceProvider Services { get; }

    public ManualTimeProvider Clock { get; }

    public string Books => Path.Combine(directory.Path, "books");

    public string Config => Path.Combine(directory.Path, "config");

    public string Scratch => directory.Path;

    public static async Task<LibraryHarness> CreateAsync(
        Action<Dictionary<string, string?>>? configure = null,
        Func<IBookReader, IBookReader>? decorate = null,
        bool realTime = false,
        Action<IServiceCollection>? services = null)
    {
        var directory = new TestDirectory("opdsy-library-");
        Directory.CreateDirectory(Path.Combine(directory.Path, "books"));
        Directory.CreateDirectory(Path.Combine(directory.Path, "config"));
        var settings = new Dictionary<string, string?>
        {
            ["Opdsy:ConfigDirectory"] = Path.Combine(directory.Path, "config"),
            ["Opdsy:BooksDirectory"] = Path.Combine(directory.Path, "books"),
            ["Opdsy:Scanning:ThrottleDelay"] = "00:00:00",
            ["Opdsy:Scanning:WatcherEnabled"] = "false",
            ["Opdsy:Scanning:BatchSize"] = "2",
        };
        configure?.Invoke(settings);

        var clock = new ManualTimeProvider();
        var collection = new ServiceCollection();
        collection.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        collection.AddLogging();
        collection.AddSingleton(realTime ? TimeProvider.System : clock);
        collection.AddOpdsyData(_ => Path.Combine(directory.Path, "config"));
        services?.Invoke(collection);
        if (decorate is not null)
        {
            collection.AddSingleton(new BookReaderRegistry([decorate(new EpubBookReader())]));
        }

        collection.AddOpdsyLibrary();
        var provider = collection.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using (var scope = provider.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DatabaseInitialiser>().InitialiseAsync(TestContext.Current.CancellationToken);
        }

        return new LibraryHarness(directory, provider, clock);
    }

    public string Book(string relativePath) => Path.Combine(Books, relativePath);

    public string AddBook(string relativePath, EpubBuilder? builder = null) =>
        (builder ?? new EpubBuilder { Title = Path.GetFileNameWithoutExtension(relativePath) }).WriteTo(Book(relativePath));

    public async Task<int> SynchroniseAsync() =>
        (await Services.GetRequiredService<LibraryCatalogue>().SynchroniseAsync(TestContext.Current.CancellationToken))[0];

    public Task<ScanResult> ScanAsync() => ScanWithAsync(TestContext.Current.CancellationToken);

    public async Task<ScanResult> ScanWithAsync(CancellationToken cancellationToken)
    {
        var id = await SynchroniseAsync();
        return await Services.GetRequiredService<LibraryScanner>().ScanAsync(id, cancellationToken);
    }

    public async Task<T> QueryAsync<T>(Func<OpdsyDbContext, Task<T>> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        await using var scope = Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<OpdsyDbContext>());
    }

    public Task<List<LibraryFile>> FilesAsync() =>
        QueryAsync(db => db.LibraryFiles.AsNoTracking().Include(f => f.Publication).OrderBy(f => f.RelativePath).ToListAsync(TestContext.Current.CancellationToken));

    public Task<List<Publication>> PublicationsAsync() =>
        QueryAsync(db => db.Publications.AsNoTracking()
            .Include(p => p.Files).Include(p => p.Contributors).ThenInclude(c => c.Contributor).Include(p => p.Tags).Include(p => p.Series).Include(p => p.Images)
            .OrderBy(p => p.Title).ToListAsync(TestContext.Current.CancellationToken));

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        using (var connection = new SqliteConnection(DataServiceCollectionExtensions.BuildConnectionString(Path.Combine(directory.Path, "config"))))
        {
            SqliteConnection.ClearPool(connection);
        }

        directory.Dispose();
    }
}
