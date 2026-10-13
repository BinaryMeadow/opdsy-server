using SharpCompress.Archives;
using SharpCompress.Readers;

namespace Opdsy.Server.Metadata.Comics;

public sealed class ComicArchiveReader(FormatLimits limits) : IBookReader
{
    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".cbz"] = MediaTypes.ComicZip,
        [".cbr"] = MediaTypes.ComicRar,
        [".cb7"] = MediaTypes.Comic7z,
        [".cbt"] = MediaTypes.ComicTar,
    };

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".avif", ".jxl",
    };

    public ComicArchiveReader()
        : this(FormatLimits.Default)
    {
    }

    public IReadOnlyCollection<string> Extensions => Types.Keys;

    public string GetMediaType(string path) => BookFiles.MediaTypeFor(path, Types);

    public Task<BookReadResult> ReadAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => Read(path, cancellationToken), cancellationToken);

    public async Task<byte[]?> ReadCoverAsync(string path, CancellationToken cancellationToken) =>
        (await ReadAsync(path, cancellationToken)).Cover;

    internal static bool IsPage(string key)
    {
        var name = key.Replace('\\', '/');
        var file = name[(name.LastIndexOf('/') + 1)..];
        return ImageExtensions.Contains(Path.GetExtension(file))
            && !file.StartsWith('.')
            && !name.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase);
    }

    private BookReadResult Read(string path, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = BookFiles.OpenSync(path);
            using var archive = ArchiveFactory.OpenArchive(stream, new ReaderOptions { LeaveStreamOpen = true });
            var entries = ListEntries(archive, cancellationToken);
            var pages = entries.Where(e => IsPage(e.Key!)).OrderBy(e => e.Key, NaturalSortComparer.Instance).ToList();
            var info = entries.Where(IsComicInfo).OrderBy(e => e.Key!.Count(c => c is '/' or '\\')).FirstOrDefault();
            var comicInfo = info is null ? null : LoadComicInfo(info);
            cancellationToken.ThrowIfCancellationRequested();
            var metadata = ComicInfoMapper.Map(comicInfo, pages.Count) with
            {
                HasUndecodablePages = pages.Exists(p => !Pages.PageImageProcessor.CanDecode(Pages.ImageHeader.MediaTypeForName(p.Key!))),
            };
            var coverEntry = SelectCover(pages, ComicInfoMapper.FrontCoverIndex(comicInfo));
            var cover = coverEntry is null || coverEntry.Size > limits.MaxCoverBytes ? null : ReadAll(coverEntry, limits.MaxCoverBytes);
            return new BookReadResult(metadata, cover);
        }
        catch (Exception ex) when (ArchiveFailures.IsReadFailure(ex))
        {
            throw new InvalidBookException("The comic archive could not be read.", ex);
        }
    }

    private List<IArchiveEntry> ListEntries(IArchive archive, CancellationToken cancellationToken)
    {
        var entries = new List<IArchiveEntry>();
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.IsDirectory || entry.Key is null)
            {
                continue;
            }

            if (entries.Count >= limits.MaxArchiveEntries)
            {
                throw new InvalidBookException("The comic archive has too many entries.");
            }

            if (entry.IsEncrypted)
            {
                throw new InvalidBookException("The comic archive is encrypted.");
            }

            ArchiveGuard.CheckEntry(entry.Size, entry.CompressedSize, limits);
            total += Math.Max(entry.Size, 0);
            if (total > limits.MaxArchiveUncompressedBytes)
            {
                throw new InvalidBookException("The comic archive exceeds the uncompressed size limit.");
            }

            entries.Add(entry);
        }

        return entries;
    }

    private static bool IsComicInfo(IArchiveEntry entry)
    {
        var key = entry.Key!.Replace('\\', '/');
        return string.Equals(key[(key.LastIndexOf('/') + 1)..], "ComicInfo.xml", StringComparison.OrdinalIgnoreCase);
    }

    private static IArchiveEntry? SelectCover(List<IArchiveEntry> pages, int? frontCover) =>
        frontCover is { } index && index >= 0 && index < pages.Count ? pages[index] : pages.FirstOrDefault();

    private System.Xml.Linq.XElement? LoadComicInfo(IArchiveEntry entry)
    {
        using var stream = Bounded(entry, limits.MaxMetadataBytes);
        return ComicInfoMapper.Load(stream);
    }

    private LimitedReadStream Bounded(IArchiveEntry entry, long cap)
    {
        var limit = ArchiveGuard.ReadLimit(entry.Size, entry.CompressedSize, Math.Min(cap, limits.MaxEntryBytes), limits);
        return new LimitedReadStream(entry.OpenEntryStream(), limit);
    }

    private byte[] ReadAll(IArchiveEntry entry, long cap)
    {
        using var stream = Bounded(entry, cap);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
