using System.IO.Compression;
using System.Xml.Linq;
using Opdsy.Server.Metadata.Covers;
using VersOne.Epub;
using VersOne.Epub.Options;

namespace Opdsy.Server.Metadata.Epub;

public sealed class EpubBookReader(FormatLimits limits) : IBookReader
{

    private const string ContainerPath = "META-INF/container.xml";
    private static readonly XNamespace ContainerNamespace = "urn:oasis:names:tc:opendocument:xmlns:container";
    private static readonly string[] XmlExtensions = [".xml", ".opf", ".ncx", ".xhtml", ".html", ".htm", ".smil", ".svg"];

    public EpubBookReader()
        : this(FormatLimits.Default)
    {
    }

    public IReadOnlyCollection<string> Extensions { get; } = [".epub"];

    public string GetMediaType(string path) => MediaTypes.Epub;

    public async Task<BookReadResult> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = OpenFile(path);
        using var book = await OpenValidatedAsync(stream, cancellationToken);
        var metadata = EpubMetadataMapper.Map(book.Schema.Package) with
        {
            NumberOfPages = EpubPageCounter.PrintPages(book.Schema),
            WordCount = await CountWordsAsync(book),
        };
        var cover = await ReadCoverAsync(book);
        return new BookReadResult(metadata, cover);
    }

    private static async Task<int?> CountWordsAsync(EpubBookRef book)
    {
        try
        {
            return await EpubPageCounter.CountWordsAsync(book);
        }
        catch (Exception ex) when (ex is EpubReaderException or InvalidDataException or IOException or InvalidOperationException or System.Xml.XmlException)
        {
            return null;
        }
    }

    public async Task<byte[]?> ReadCoverAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = OpenFile(path);
        using var book = await OpenValidatedAsync(stream, cancellationToken);
        return await ReadCoverAsync(book);
    }

    internal static void Validate(Stream stream, FormatLimits limits)
    {
        using var zip = OpenZip(stream);
        if (zip.Entries.Count > limits.MaxArchiveEntries)
        {
            throw new InvalidBookException("The EPUB has too many entries.");
        }

        foreach (var entry in zip.Entries)
        {
            ValidateEntry(entry, limits);
        }

        var opfPath = ReadRootFilePath(zip);
        var opf = zip.GetEntry(opfPath) ?? throw new InvalidBookException("The EPUB package document is missing.");
        LoadSecure(opf);
    }

    private static FileStream OpenFile(string path) => BookFiles.Open(path);

    private async Task<EpubBookRef> OpenValidatedAsync(Stream stream, CancellationToken cancellationToken)
    {
        Validate(stream, limits);
        cancellationToken.ThrowIfCancellationRequested();
        stream.Position = 0;
        try
        {
            return await EpubReader.OpenBookAsync(stream, ReaderOptions())
                ?? throw new InvalidBookException("The EPUB could not be opened.");
        }
        catch (Exception ex) when (ex is EpubReaderException or InvalidDataException or System.Xml.XmlException or InvalidOperationException or ArgumentException or IOException)
        {
            throw new InvalidBookException("The EPUB could not be read.", ex);
        }
    }

    private static EpubReaderOptions ReaderOptions()
    {
        var options = new EpubReaderOptions(EpubReaderOptionsPreset.RELAXED);
        options.Epub2NcxReaderOptions.IgnoreTocFileIsNotValidXmlError = true;
        options.Epub2NcxReaderOptions.IgnoreTocFileIsTooLargeError = true;
        options.Epub3NavDocumentReaderOptions.IgnoreNavFileIsNotValidXmlError = true;
        options.Epub3NavDocumentReaderOptions.IgnoreNavFileIsTooLargeError = true;
        options.Epub2NcxReaderOptions.IgnoreMissingTocFileError = true;
        options.Epub2NcxReaderOptions.IgnoreMissingTocManifestItemError = true;
        options.Epub2NcxReaderOptions.IgnoreMissingContentForNavigationPoints = true;
        options.Epub2NcxReaderOptions.IgnoreMissingDocTitleElementError = true;
        options.Epub3NavDocumentReaderOptions.IgnoreMissingNavFileError = true;
        options.Epub3NavDocumentReaderOptions.IgnoreMissingNavManifestItemError = true;
        options.Epub3NavDocumentReaderOptions.SkipNavsWithMissingOlElements = true;
        options.PackageReaderOptions.SkipDuplicateManifestItemIds = true;
        options.PackageReaderOptions.SkipDuplicateManifestHrefs = true;
        options.ContentReaderOptions.IgnoreMissingFileError = true;
        options.ContentReaderOptions.SkipItemsWithDuplicateHrefs = true;
        options.ContentReaderOptions.SkipItemsWithDuplicateFilePaths = true;
        options.ContentReaderOptions.SkipItemsWithDuplicateUrls = true;
        options.SpineReaderOptions.IgnoreMissingContentFiles = true;
        return options;
    }

    private async Task<byte[]?> ReadCoverAsync(EpubBookRef book)
    {
        try
        {
            var cover = await book.ReadCoverAsync();
            if (cover is not { Length: > 0 })
            {
                cover = await EpubCoverFinder.FindAsync(book);
                return IsUsable(cover) && CoverImageProcessor.LooksLikeCover(cover!) ? cover : null;
            }

            return IsUsable(cover) ? cover : null;
        }
        catch (Exception ex) when (ex is EpubReaderException or InvalidDataException or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    private bool IsUsable(byte[]? cover) =>
        cover is { Length: > 0 } && cover.Length <= limits.MaxCoverBytes && !PlaceholderCoverDetector.IsPlaceholder(cover);

    private static ZipArchive OpenZip(Stream stream)
    {
        try
        {
            stream.Position = 0;
            return new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidBookException("The EPUB is not a valid ZIP archive.", ex);
        }
    }

    private static void ValidateEntry(ZipArchiveEntry entry, FormatLimits limits)
    {
        var name = entry.FullName;
        if (name.Contains('\\', StringComparison.Ordinal) || name.StartsWith('/') || name.Contains(':', StringComparison.Ordinal)
            || name.Contains('\0', StringComparison.Ordinal) || name.Split('/').Any(s => s == ".."))
        {
            throw new InvalidBookException("The EPUB contains an unsafe entry name.");
        }

        if (entry.Length > limits.MaxMetadataBytes && XmlExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidBookException("The EPUB contains an oversized XML document.");
        }
    }

    private static string ReadRootFilePath(ZipArchive zip)
    {
        var container = zip.GetEntry(ContainerPath) ?? throw new InvalidBookException("The EPUB container document is missing.");
        var rootFile = LoadSecure(container).Descendants(ContainerNamespace + "rootfile").FirstOrDefault();
        var path = rootFile?.Attribute("full-path")?.Value;
        return string.IsNullOrWhiteSpace(path) ? throw new InvalidBookException("The EPUB container has no package document.") : path;
    }

    private static XDocument LoadSecure(ZipArchiveEntry entry)
    {
        try
        {
            using var stream = entry.Open();
            return SecureXml.Load(stream);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidBookException("The EPUB contains a corrupt entry.", ex);
        }
    }
}
