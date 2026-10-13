using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Opdsy.Server.Library.Organisation;

namespace Opdsy.Server.Library.Configuration;

public enum LibrarySource
{
    Configuration,
    Managed,
}

public sealed record StoredLibrary(LibraryDefinition Definition, LibrarySource Source);

public sealed record LibraryChangeResult(bool Succeeded, bool NotFound, IReadOnlyList<string> Errors)
{
    public static LibraryChangeResult Success { get; } = new(true, false, []);

    public static LibraryChangeResult Missing { get; } = new(false, true, []);

    public static LibraryChangeResult Invalid(IReadOnlyList<string> errors) => new(false, false, errors);
}

public sealed class LibraryDefinitionStore(IOptions<LibraryOptions> options) : IDisposable
{
    public const string FileName = "libraries.json";
    private readonly SemaphoreSlim gate = new(1, 1);
    private List<LibraryDefinition>? managed;
    private bool loaded;

    public void Dispose() => gate.Dispose();

    private string FilePath => Path.Combine(options.Value.ConfigDirectory, FileName);

    public IReadOnlyList<StoredLibrary> List()
    {
        var current = Managed();
        var configured = options.Value.Libraries.Select(d => new StoredLibrary(d, LibrarySource.Configuration));
        if (current is null)
        {
            return options.Value.Libraries.Count == 0
                ? [new StoredLibrary(DefaultLibrary(), LibrarySource.Managed)]
                : [.. configured];
        }

        return [.. configured, .. current.Select(d => new StoredLibrary(d, LibrarySource.Managed))];
    }

    public IReadOnlyList<ResolvedLibrary> ResolveLibraries()
    {
        var all = List();
        return all.Count == 0 ? [] : Compose([.. all.Select(l => l.Definition)]).ResolveLibraries();
    }

    public Task<LibraryChangeResult> AddAsync(LibraryDefinition definition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return ChangeAsync(list =>
        {
            list.Add(definition);
            return true;
        }, cancellationToken);
    }

    public Task<LibraryChangeResult> UpdateAsync(string name, LibraryDefinition definition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return ChangeAsync(list =>
        {
            var index = list.FindIndex(d => Matches(d, name));
            if (index < 0)
            {
                return false;
            }

            list[index] = definition;
            return true;
        }, cancellationToken);
    }

    public Task<LibraryChangeResult> RemoveAsync(string name, CancellationToken cancellationToken) =>
        ChangeAsync(list => list.RemoveAll(d => Matches(d, name)) > 0, cancellationToken);

    public bool IsManaged(string name) => List().Any(l => l.Source == LibrarySource.Managed && Matches(l.Definition, name));

    private async Task<LibraryChangeResult> ChangeAsync(Func<List<LibraryDefinition>, bool> change, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var next = Managed()?.ToList() ?? (options.Value.Libraries.Count == 0 ? [DefaultLibrary()] : []);
            if (!change(next))
            {
                return LibraryChangeResult.Missing;
            }

            var merged = options.Value.Libraries.Concat(next).ToList();
            if (merged.Count > 0)
            {
                var result = new LibraryOptionsValidator().Validate(null, Compose(merged));
                if (result.Failed)
                {
                    return LibraryChangeResult.Invalid([.. result.Failures ?? []]);
                }
            }

            Directory.CreateDirectory(options.Value.ConfigDirectory);
            var temporary = FilePath + ".tmp";
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(next, LibraryDefinitionJsonContext.Default.ListLibraryDefinition), cancellationToken);
            File.Move(temporary, FilePath, overwrite: true);
            managed = next;
            loaded = true;
            return LibraryChangeResult.Success;
        }
        finally
        {
            gate.Release();
        }
    }

    private List<LibraryDefinition>? Managed()
    {
        if (loaded)
        {
            return managed;
        }

        managed = File.Exists(FilePath)
            ? JsonSerializer.Deserialize(File.ReadAllText(FilePath), LibraryDefinitionJsonContext.Default.ListLibraryDefinition) ?? []
            : null;
        loaded = true;
        return managed;
    }

    private LibraryOptions Compose(List<LibraryDefinition> libraries)
    {
        var source = options.Value;
        return new LibraryOptions
        {
            ConfigDirectory = source.ConfigDirectory,
            BooksDirectory = source.BooksDirectory,
            Libraries = libraries,
            Scanning = source.Scanning,
            Cache = source.Cache,
            Formats = source.Formats,
            Pages = source.Pages,
        };
    }

    private static LibraryDefinition DefaultLibrary() => new() { Name = LibraryOptions.DefaultLibraryName };

    private static bool Matches(LibraryDefinition definition, string name) =>
        string.Equals(definition.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase);
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true, UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(List<LibraryDefinition>))]
[JsonSerializable(typeof(HybridRuleDefinition))]
internal sealed partial class LibraryDefinitionJsonContext : JsonSerializerContext;
