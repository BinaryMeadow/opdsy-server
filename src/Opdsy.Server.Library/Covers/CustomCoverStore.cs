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

    public void Delete(string publicationIdentifier) => File.Delete(PathOf(publicationIdentifier));

    private string PathOf(string publicationIdentifier)
    {
        ArgumentNullException.ThrowIfNull(publicationIdentifier);
        var name = CoverStore.Prefix(publicationIdentifier)["covers/".Length..].TrimEnd('/');
        return Path.Combine(directory, name + ".img");
    }
}
