namespace Opdsy.Server.Metadata;

public interface IBookReader
{
    IReadOnlyCollection<string> Extensions { get; }

    string GetMediaType(string path);

    Task<BookReadResult> ReadAsync(string path, CancellationToken cancellationToken);

    Task<byte[]?> ReadCoverAsync(string path, CancellationToken cancellationToken);
}

public sealed class BookReaderRegistry
{
    private readonly Dictionary<string, IBookReader> readers = new(StringComparer.OrdinalIgnoreCase);

    public BookReaderRegistry(IEnumerable<IBookReader> readers)
    {
        ArgumentNullException.ThrowIfNull(readers);
        foreach (var reader in readers)
        {
            foreach (var extension in reader.Extensions)
            {
                this.readers[extension] = reader;
            }
        }
    }

    public IReadOnlyCollection<string> Extensions => readers.Keys;

    public bool TryGet(string path, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IBookReader? reader) =>
        readers.TryGetValue(Path.GetExtension(path), out reader);

    public bool IsSupported(string path) => readers.ContainsKey(Path.GetExtension(path));
}

public sealed class InvalidBookException : Exception
{
    public InvalidBookException()
    {
    }

    public InvalidBookException(string message)
        : base(message)
    {
    }

    public InvalidBookException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
