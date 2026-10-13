using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace Opdsy.Server.Metadata.Pages;

public sealed record PageInfo(int Index, string EntryName, string MediaType, int? Width, int? Height, long Length);

public sealed record PageListing(bool IsSolid, IReadOnlyList<PageInfo> Pages);

public sealed class ComicPageReader(FormatLimits limits)
{
    public ComicPageReader()
        : this(FormatLimits.Default)
    {
    }

    public PageListing List(string path, Action<PageInfo, byte[]>? onSolidPage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            using var stream = BookFiles.OpenSync(path);
            using var archive = ArchiveFactory.OpenArchive(stream, new ReaderOptions { LeaveStreamOpen = true });
            var entries = PageEntries(archive, cancellationToken);
            return archive.IsSolid
                ? new PageListing(true, ExtractSequentially(archive, entries, onSolidPage, cancellationToken))
                : new PageListing(false, [.. entries.Select((e, i) => Probe(e, i))]);
        }
        catch (Exception ex) when (ArchiveFailures.IsReadFailure(ex))
        {
            throw new InvalidBookException("The comic archive could not be read.", ex);
        }
    }

    public byte[] ReadPage(string path, string entryName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            using var stream = BookFiles.OpenSync(path);
            using var archive = ArchiveFactory.OpenArchive(stream, new ReaderOptions { LeaveStreamOpen = true });
            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!entry.IsDirectory && string.Equals(entry.Key, entryName, StringComparison.Ordinal))
                {
                    Check(entry);
                    using var source = entry.OpenEntryStream();
                    return ReadEntry(source, entry);
                }
            }
        }
        catch (Exception ex) when (ArchiveFailures.IsReadFailure(ex))
        {
            throw new InvalidBookException("The comic archive could not be read.", ex);
        }

        throw new InvalidBookException("The page is no longer in the comic archive.");
    }

    private List<IArchiveEntry> PageEntries(IArchive archive, CancellationToken cancellationToken)
    {
        var pages = new List<IArchiveEntry>();
        var count = 0;
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.IsDirectory || entry.Key is null)
            {
                continue;
            }

            if (++count > limits.MaxArchiveEntries)
            {
                throw new InvalidBookException("The comic archive has too many entries.");
            }

            total += Math.Max(entry.Size, 0);
            if (total > limits.MaxArchiveUncompressedBytes)
            {
                throw new InvalidBookException("The comic archive exceeds the uncompressed size limit.");
            }

            if (Comics.ComicArchiveReader.IsPage(entry.Key))
            {
                Check(entry);
                pages.Add(entry);
            }
        }

        pages.Sort((a, b) => NaturalSortComparer.Instance.Compare(a.Key, b.Key));
        return pages;
    }

    private void Check(IArchiveEntry entry)
    {
        if (entry.IsEncrypted)
        {
            throw new InvalidBookException("The comic archive is encrypted.");
        }

        ArchiveGuard.CheckEntry(entry.Size, entry.CompressedSize, limits);
    }

    private long ReadLimit(IEntry entry) =>
        ArchiveGuard.ReadLimit(entry.Size, entry.CompressedSize, Math.Min(limits.MaxPageBytes, limits.MaxEntryBytes), limits);

    private byte[] ReadEntry(Stream source, IEntry entry)
    {
        var limit = ReadLimit(entry);
        if (entry.Size <= 0 || entry.Size > limit)
        {
            return LimitedReadStream.ReadAll(source, limit);
        }

        var buffer = new byte[entry.Size];
        using var limited = new LimitedReadStream(source, limit);
        var read = limited.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        return read == buffer.Length ? buffer : buffer[..read];
    }

    private PageInfo Probe(IArchiveEntry entry, int index)
    {
        var buffer = new byte[(int)Math.Clamp(entry.Size <= 0 ? ImageHeader.ProbeBytes : entry.Size, 1, ImageHeader.ProbeBytes)];
        using var source = new LimitedReadStream(entry.OpenEntryStream(), ReadLimit(entry));
        var read = source.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        return Describe(entry.Key!, index, buffer.AsSpan(0, read), entry.Size);
    }

    private List<PageInfo> ExtractSequentially(IArchive archive, List<IArchiveEntry> entries, Action<PageInfo, byte[]>? onPage, CancellationToken cancellationToken)
    {
        var order = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < entries.Count; i++)
        {
            order.TryAdd(entries[i].Key!, i);
        }

        var pages = new PageInfo?[entries.Count];
        using var reader = archive.ExtractAllEntries();
        while (reader.MoveToNextEntry())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.Entry.IsDirectory || reader.Entry.Key is not { } key || !order.TryGetValue(key, out var index) || pages[index] is not null)
            {
                continue;
            }

            using var source = reader.OpenEntryStream();
            var data = ReadEntry(source, reader.Entry);
            var page = Describe(key, index, data, data.Length);
            pages[index] = page;
            onPage?.Invoke(page, data);
        }

        return [.. pages.Select((p, i) => p ?? new PageInfo(i, entries[i].Key!, ImageHeader.MediaTypeForName(entries[i].Key!), null, null, Math.Max(entries[i].Size, 0)))];
    }

    private static PageInfo Describe(string key, int index, ReadOnlySpan<byte> header, long length)
    {
        var dimensions = ImageHeader.Read(header);
        return new PageInfo(index, key, dimensions?.MediaType ?? ImageHeader.MediaTypeForName(key), dimensions?.Width, dimensions?.Height, Math.Max(length, 0));
    }
}
