using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Organisation;

namespace Opdsy.Server.Library.Scanning;

public sealed partial class LibraryCatalogue(
    IServiceScopeFactory scopes,
    LibraryDefinitionStore store,
    TimeProvider timeProvider,
    ILogger<LibraryCatalogue> logger) : IConfiguredLibraries
{
    private volatile IReadOnlySet<int>? configuredIds;
    private volatile IReadOnlyDictionary<int, string> configured = new Dictionary<int, string>();
    private volatile IReadOnlyDictionary<int, LibraryOrganisation> organisations = new Dictionary<int, LibraryOrganisation>();
    private volatile IReadOnlyDictionary<int, ResolvedLibrary> definitions = new Dictionary<int, ResolvedLibrary>();

    public IReadOnlyList<int> ConfiguredLibraryIds => [.. configured.Keys];

    IReadOnlySet<int>? IConfiguredLibraries.ConfiguredIds => configuredIds;

    public string? RootPathOf(int libraryId) => configured.GetValueOrDefault(libraryId);

    public LibraryOrganisation OrganisationOf(int libraryId) => organisations.GetValueOrDefault(libraryId) ?? LibraryOrganisation.Filesystem;

    public ResolvedLibrary? DefinitionOf(int libraryId) => definitions.GetValueOrDefault(libraryId);

    public IReadOnlyList<int> SubfolderMatchingSkipped => [.. definitions.Where(d => d.Value.SkipSubfolderMatching).Select(d => d.Key)];

    public async Task<IReadOnlyList<int>> SynchroniseAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var existing = await db.Libraries.ToListAsync(cancellationToken);
        var active = new List<(Data.Entities.Library Library, ResolvedLibrary Definition)>();
        foreach (var definition in store.ResolveLibraries())
        {
            active.Add((Apply(db, existing, definition), definition));
        }

        foreach (var retired in existing.Except(active.Select(a => a.Library)))
        {
            retired.IsOffline = true;
            LogLibraryNotConfigured(retired.Name);
        }

        await db.SaveChangesAsync(cancellationToken);
        configured = active.ToDictionary(a => a.Library.Id, a => a.Library.RootPath);
        organisations = active.ToDictionary(a => a.Library.Id, a => a.Definition.Organisation);
        definitions = active.ToDictionary(a => a.Library.Id, a => a.Definition);
        configuredIds = configured.Keys.ToHashSet();
        return ConfiguredLibraryIds;
    }

    private Data.Entities.Library Apply(OpdsyDbContext db, List<Data.Entities.Library> existing, ResolvedLibrary definition)
    {
        var library = existing.FirstOrDefault(l => string.Equals(l.Name, definition.Name, StringComparison.OrdinalIgnoreCase))
            ?? existing.FirstOrDefault(l => l.RootPath == definition.RootPath);
        if (library is null)
        {
            var position = existing.Count == 0 ? 0 : existing.Max(l => l.Position) + 1;
            library = new Data.Entities.Library { Name = definition.Name, RootPath = definition.RootPath, CreatedAt = timeProvider.GetUtcNow(), Position = position };
            db.Libraries.Add(library);
            existing.Add(library);
            LogLibraryAdded(definition.Name, definition.RootPath);
        }

        library.Name = definition.Name;
        library.RootPath = definition.RootPath;
        library.OrganisationMode = definition.Organisation.Mode;
        library.Kind = definition.Kind;
        library.ExcludeFromAuthors = definition.ExcludeFromAuthors;
        library.IncludePatterns = [.. definition.Include];
        library.ExcludePatterns = [.. definition.Exclude];
        return library;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Library {Library} added at {RootPath}")]
    private partial void LogLibraryAdded(string library, string rootPath);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Library {Library} is no longer configured; its publications are kept and it is no longer scanned")]
    private partial void LogLibraryNotConfigured(string library);
}
