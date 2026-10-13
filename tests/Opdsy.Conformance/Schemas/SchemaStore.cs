using System.Security.Cryptography;

namespace Opdsy.Conformance.Schemas;

internal sealed class SchemaStore(SchemaLock schemaLock, string cacheDirectory)
{
    public async Task EnsureAsync(HttpClient http, TextWriter log, CancellationToken cancellationToken)
    {
        foreach (var source in schemaLock.Sources)
        {
            foreach (var file in source.Files)
            {
                var path = LocalPath(source, file);
                if (File.Exists(path) && await HashMatchesAsync(path, file, cancellationToken))
                {
                    continue;
                }

                await log.WriteLineAsync($"Fetching {source.Repository}@{source.Commit[..7]} {file.Path}");
                var bytes = await http.GetByteArrayAsync(source.RawUri(file), cancellationToken);
                if (!Matches(bytes, file))
                {
                    throw new InvalidDataException($"Checksum mismatch for {source.Repository}/{file.Path}; refusing to use it.");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllBytesAsync(path, bytes, cancellationToken);
            }
        }
    }

    public string? Resolve(Uri uri)
    {
        foreach (var source in schemaLock.Sources)
        {
            var relative = source.BaseUri.MakeRelativeUri(uri).OriginalString;
            var file = source.Files.FirstOrDefault(f => f.Path == relative);
            if (file is not null && source.BaseUri.IsBaseOf(uri))
            {
                return LocalPath(source, file);
            }
        }

        return null;
    }

    public string LocalPath(SchemaSource source, SchemaFile file) =>
        Path.Combine(cacheDirectory, source.CacheFolder, file.Path);

    private static async Task<bool> HashMatchesAsync(string path, SchemaFile file, CancellationToken cancellationToken) =>
        Matches(await File.ReadAllBytesAsync(path, cancellationToken), file);

    private static bool Matches(byte[] bytes, SchemaFile file) =>
        Convert.ToHexStringLower(SHA256.HashData(bytes)) == file.Sha256;
}
