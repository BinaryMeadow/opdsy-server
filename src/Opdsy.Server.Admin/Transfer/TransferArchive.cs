using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Opdsy.Server.Admin.Transfer;

public static class TransferArchive
{
    public const string Format = "opdsy-server-export";
    public const int Version = 1;
    public const string MediaType = "application/zip";
    public const long MaxArchiveBytes = 256L * 1024 * 1024;
    public const long MaxEntryBytes = 128L * 1024 * 1024;
    public const long MaxTotalBytes = 512L * 1024 * 1024;
    public const string ManifestEntry = "manifest.json";
    public const string ConfigurationEntry = "configuration.json";
    public const string UsersEntry = "users.json";
    public const string MetadataEntry = "metadata.json";
    public const string ProgressEntry = "progress.json";
    public const string FavouritesEntry = "favourites.json";
    public const string AnnotationsEntry = "annotations.json";
    public const string FolderFavouritesEntry = "folder-favourites.json";

    private static readonly string[] EntryNames = [ManifestEntry, ConfigurationEntry, UsersEntry, MetadataEntry, ProgressEntry, FavouritesEntry, AnnotationsEntry, FolderFavouritesEntry];

    public static void Write(Stream destination, TransferContents contents)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(contents);
        using var zip = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
        WriteEntry(zip, ManifestEntry, contents.Manifest, TransferJsonContext.Default.TransferManifest);
        WriteEntry(zip, ConfigurationEntry, contents.Configuration, TransferJsonContext.Default.TransferConfiguration);
        WriteEntry(zip, UsersEntry, contents.Users, TransferJsonContext.Default.IReadOnlyListUserRecord);
        WriteEntry(zip, MetadataEntry, contents.Metadata, TransferJsonContext.Default.IReadOnlyListTransferMetadata);
        WriteEntry(zip, ProgressEntry, contents.Progress, TransferJsonContext.Default.IReadOnlyListTransferProgress);
        WriteEntry(zip, FavouritesEntry, contents.Favourites, TransferJsonContext.Default.IReadOnlyListTransferFavourite);
        WriteEntry(zip, AnnotationsEntry, contents.Annotations, TransferJsonContext.Default.IReadOnlyListTransferAnnotation);
        WriteEntry(zip, FolderFavouritesEntry, contents.FolderFavourites, TransferJsonContext.Default.IReadOnlyListTransferFolderFavourite);
    }

    public static TransferContents Read(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ZipArchive zip;
        try
        {
            zip = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException)
        {
            throw new TransferException("The file is not a valid export archive.");
        }

        using (zip)
        {
            var entries = Collect(zip);
            var total = 0L;
            var manifest = ReadEntry(entries, ManifestEntry, TransferJsonContext.Default.TransferManifest, ref total);
            if (!string.Equals(manifest.Format, Format, StringComparison.Ordinal))
            {
                throw new TransferException("The archive is not an OPDSy Server export.");
            }

            if (manifest.Version != Version)
            {
                throw new TransferException($"Export format version {manifest.Version} is not supported; this server reads version {Version}.");
            }

            return new TransferContents(
                manifest,
                ReadEntry(entries, ConfigurationEntry, TransferJsonContext.Default.TransferConfiguration, ref total),
                ReadEntry(entries, UsersEntry, TransferJsonContext.Default.IReadOnlyListUserRecord, ref total),
                ReadEntry(entries, MetadataEntry, TransferJsonContext.Default.IReadOnlyListTransferMetadata, ref total),
                ReadEntry(entries, ProgressEntry, TransferJsonContext.Default.IReadOnlyListTransferProgress, ref total))
            {
                Favourites = entries.ContainsKey(FavouritesEntry)
                    ? ReadEntry(entries, FavouritesEntry, TransferJsonContext.Default.IReadOnlyListTransferFavourite, ref total)
                    : [],
                Annotations = entries.ContainsKey(AnnotationsEntry)
                    ? ReadEntry(entries, AnnotationsEntry, TransferJsonContext.Default.IReadOnlyListTransferAnnotation, ref total)
                    : [],
                FolderFavourites = entries.ContainsKey(FolderFavouritesEntry)
                    ? ReadEntry(entries, FolderFavouritesEntry, TransferJsonContext.Default.IReadOnlyListTransferFolderFavourite, ref total)
                    : [],
            };
        }
    }

    private static Dictionary<string, ZipArchiveEntry> Collect(ZipArchive zip)
    {
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        if (zip.Entries.Count > EntryNames.Length)
        {
            throw new TransferException("The archive contains unexpected files.");
        }

        foreach (var entry in zip.Entries)
        {
            if (!EntryNames.Contains(entry.FullName, StringComparer.Ordinal))
            {
                throw new TransferException("The archive contains unexpected files.");
            }

            if (!entries.TryAdd(entry.FullName, entry))
            {
                throw new TransferException("The archive contains duplicate files.");
            }
        }

        return entries;
    }

    private static T ReadEntry<T>(Dictionary<string, ZipArchiveEntry> entries, string name, JsonTypeInfo<T> type, ref long total)
    {
        if (!entries.TryGetValue(name, out var entry))
        {
            throw new TransferException($"The archive is missing {name}.");
        }

        if (entry.Length > MaxEntryBytes || total + entry.Length > MaxTotalBytes)
        {
            throw new TransferException($"{name} is too large.");
        }

        var bytes = ReadBounded(entry, name);
        total += bytes.Length;
        if (total > MaxTotalBytes)
        {
            throw new TransferException($"{name} is too large.");
        }

        try
        {
            return JsonSerializer.Deserialize(bytes, type) ?? throw new TransferException($"{name} is empty.");
        }
        catch (JsonException ex)
        {
            throw new TransferException($"{name} is not valid: {ex.Message}");
        }
    }

    private static byte[] ReadBounded(ZipArchiveEntry entry, string name)
    {
        try
        {
            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (buffer.Length + read > MaxEntryBytes)
                {
                    throw new TransferException($"{name} is too large.");
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
        catch (InvalidDataException)
        {
            throw new TransferException($"{name} could not be read.");
        }
    }

    private static void WriteEntry<T>(ZipArchive zip, string name, T value, JsonTypeInfo<T> type)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        JsonSerializer.Serialize(stream, value, type);
    }
}

public sealed class TransferException : Exception
{
    public TransferException()
    {
    }

    public TransferException(string message)
        : base(message)
    {
    }

    public TransferException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
