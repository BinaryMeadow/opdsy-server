using System.Text.Json;

namespace Opdsy.Conformance.Schemas;

internal sealed record SchemaLock(IReadOnlyList<SchemaSource> Sources)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static SchemaLock Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Schemas", "schemas.lock.json");
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<SchemaLock>(stream, JsonOptions)
            ?? throw new InvalidOperationException($"Could not read {path}.");
    }
}

internal sealed record SchemaSource(string Repository, string Commit, Uri BaseUri, IReadOnlyList<SchemaFile> Files)
{
    public string CacheFolder => Path.Combine(Repository.Replace('/', '_'), Commit);

    public Uri RawUri(SchemaFile file) =>
        new($"https://raw.githubusercontent.com/{Repository}/{Commit}/schema/{file.Path}");
}

internal sealed record SchemaFile(string Path, string Sha256);
