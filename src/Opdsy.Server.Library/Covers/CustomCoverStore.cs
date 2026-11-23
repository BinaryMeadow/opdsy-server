namespace Opdsy.Server.Library.Covers;

public sealed class CustomCoverStore(string directory)
{
    public const string DirectoryName = "covers";

    public bool Exists(string publicationIdentifier) => File.Exists(PathOf(publicationIdentifier));

    public async Task<byte[]?> ReadAsync(string publicationIdentifier, CancellationToken cancellationToken)
    {
        var path = PathOf(publicationIdentifier);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken) : null;
    }

    public async Task WriteAsync(string publicationIdentifier, byte[] data, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        var path = PathOf(publicationIdentifier);
        var temporary = path + ".tmp";
        await File.WriteAllBytesAsync(temporary, data, cancellationToken);
        File.Move(temporary, path, overwrite: true);
    }

    public void Delete(string publicationIdentifier)
    {
        if (Directory.Exists(directory))
        {
            File.Delete(PathOf(publicationIdentifier));
        }
    }

    public int DeleteAllExcept(IEnumerable<string> publicationIdentifiers, DateTimeOffset writtenBefore)
    {
        ArgumentNullException.ThrowIfNull(publicationIdentifiers);
        if (!Directory.Exists(directory))
        {
            return 0;
        }

        var keep = publicationIdentifiers.Select(i => Path.GetFullPath(PathOf(i))).ToHashSet(StringComparer.Ordinal);
        var removed = 0;
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles())
        {
            if (!keep.Contains(file.FullName) && file.LastWriteTimeUtc < writtenBefore.UtcDateTime)
            {
                file.Delete();
                removed++;
            }
        }

        return removed;
    }

    private string PathOf(string publicationIdentifier)
    {
        ArgumentNullException.ThrowIfNull(publicationIdentifier);
        var name = CoverStore.Prefix(publicationIdentifier)["covers/".Length..].TrimEnd('/');
        return Path.Combine(directory, name + ".img");
    }
}
