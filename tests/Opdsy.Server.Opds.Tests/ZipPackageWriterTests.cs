using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Opdsy.Server.Opds.Packaging;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Opds.Tests;

public sealed class ZipPackageWriterTests : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2024, 5, 6, 7, 8, 10, TimeSpan.Zero);

    private readonly TestDirectory directory = new("opdsy-zip-");

    [Fact]
    public async Task Small_packages_use_classic_records_and_read_back()
    {
        var entries = Entries(3);

        var layout = ZipPackageWriter.Build(entries);
        var bytes = Read(layout);

        Assert.False(layout.Zip64);
        Assert.Equal(layout.Length, bytes.Length);
        await AssertReadsBackAsync(bytes, entries);
    }

    [Fact]
    public async Task Forced_zip64_records_read_back_with_the_same_contents()
    {
        var entries = Entries(4);

        var layout = ZipPackageWriter.Build(entries, new ZipLimits(65, 3));
        var bytes = Read(layout);

        Assert.True(layout.Zip64);
        Assert.Equal(layout.Length, bytes.Length);
        var second = ((MemorySegment)layout.Segments[2]).Data.ToArray();
        Assert.Equal(20, BinaryPrimitives.ReadUInt16LittleEndian(second.AsSpan(28)));
        Assert.Equal(0x0001, BinaryPrimitives.ReadUInt16LittleEndian(second.AsSpan(ZipPackageWriter.LocalHeaderLength + Encoding.UTF8.GetByteCount(entries[1].Name))));
        Assert.Contains(Signature(0x06064B50), Windows(bytes));
        Assert.Contains(Signature(0x07064B50), Windows(bytes));
        await AssertReadsBackAsync(bytes, entries);
    }

    [Theory]
    [InlineData(uint.MaxValue - 1L, false)]
    [InlineData(uint.MaxValue, true)]
    [InlineData(5L * 1024 * 1024 * 1024, true)]
    public void Entries_at_the_four_gigabyte_boundary_switch_to_zip64(long size, bool zip64)
    {
        var entry = new ZipEntrySource("audio/big.mp3", 0, Modified, new FileSegment("unused", 0, size));

        var layout = ZipPackageWriter.Build([entry]);
        var header = ((MemorySegment)layout.Segments[0]).Data.ToArray();
        var central = ((MemorySegment)layout.Segments[2]).Data.ToArray();

        Assert.True(layout.Zip64);
        Assert.Equal(ZipPackageWriter.Zip64EndRecordLength + ZipPackageWriter.Zip64LocatorLength + ZipPackageWriter.EndRecordLength, layout.Segments[3].Length);
        Assert.Equal(zip64 ? uint.MaxValue : (uint)size, BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(22)));
        Assert.Equal(zip64 ? 45 : 20, BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(4)));
        Assert.Equal(zip64 ? 20 : 0, BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(28)));
        Assert.Equal(ZipPackageWriter.LocalHeaderSize(entry.Name, size), header.Length);
        Assert.Equal(zip64 ? 20 : 0, BinaryPrimitives.ReadUInt16LittleEndian(central.AsSpan(30)));
        Assert.Equal(header.Length + size + central.Length + layout.Segments[3].Length, layout.Length);
        if (zip64)
        {
            Assert.Equal(size, BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(header.Length - 8)));
        }
    }

    [Fact]
    public void Offsets_beyond_four_gigabytes_are_recorded_in_the_central_directory()
    {
        var entries = new List<ZipEntrySource>
        {
            new("a.mp3", 0, Modified, new FileSegment("unused", 0, uint.MaxValue - 10L)),
            new("b.mp3", 0, Modified, new FileSegment("unused", 0, 100)),
        };

        var layout = ZipPackageWriter.Build(entries);
        var central = ((MemorySegment)layout.Segments[4]).Data.ToArray();
        var end = ((MemorySegment)layout.Segments[5]).Data.ToArray();
        var second = central.AsSpan(ZipPackageWriter.CentralHeaderLength + 5);
        var expectedOffset = ZipPackageWriter.LocalHeaderLength + 5 + (uint.MaxValue - 10L);

        Assert.True(layout.Zip64);
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(central.AsSpan(30)));
        Assert.Equal(uint.MaxValue, BinaryPrimitives.ReadUInt32LittleEndian(second[42..]));
        Assert.Equal(12, BinaryPrimitives.ReadUInt16LittleEndian(second[30..]));
        Assert.Equal(expectedOffset, BinaryPrimitives.ReadInt64LittleEndian(second.Slice(ZipPackageWriter.CentralHeaderLength + 5 + 4, 8)));
        Assert.Equal(ZipPackageWriter.Zip64EndRecordLength + ZipPackageWriter.Zip64LocatorLength + ZipPackageWriter.EndRecordLength, end.Length);
        Assert.Equal(uint.MaxValue, BinaryPrimitives.ReadUInt32LittleEndian(end.AsSpan(end.Length - 6)));
    }

    [Theory]
    [InlineData(65534, false)]
    [InlineData(65535, true)]
    [InlineData(70000, true)]
    public void Entry_counts_at_the_classic_limit_switch_to_zip64(int count, bool zip64)
    {
        var data = new MemorySegment(new byte[] { 1 });
        var entries = Enumerable.Range(0, count).Select(i => new ZipEntrySource("e" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), 0, Modified, data)).ToList();

        var layout = ZipPackageWriter.Build(entries);
        var end = ((MemorySegment)layout.Segments[^1]).Data.ToArray();
        var classic = end.AsSpan(end.Length - ZipPackageWriter.EndRecordLength);

        Assert.Equal(zip64, layout.Zip64);
        Assert.Equal(zip64 ? ZipPackageWriter.Zip64EndRecordLength + ZipPackageWriter.Zip64LocatorLength + ZipPackageWriter.EndRecordLength : ZipPackageWriter.EndRecordLength, end.Length);
        Assert.Equal(zip64 ? ushort.MaxValue : count, BinaryPrimitives.ReadUInt16LittleEndian(classic[10..]));
        if (zip64)
        {
            Assert.Equal(count, BinaryPrimitives.ReadInt64LittleEndian(end.AsSpan(32)));
        }
    }

    [Fact]
    public void Dos_dates_are_clamped_to_the_representable_range()
    {
        Assert.Equal(((ushort)0, (ushort)33), ZipPackageWriter.DosDateTime(new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        Assert.Equal(((ushort)((7 << 11) | (8 << 5) | 5), (ushort)((44 << 9) | (5 << 5) | 6)), ZipPackageWriter.DosDateTime(Modified));
        Assert.Equal(127, ZipPackageWriter.DosDateTime(new DateTimeOffset(2200, 1, 1, 0, 0, 0, TimeSpan.Zero)).Date >> 9);
    }

    [Fact]
    public void Segmented_stream_reads_and_seeks_across_segments()
    {
        var path = directory.Combine("data.bin");
        File.WriteAllBytes(path, Enumerable.Range(0, 100).Select(i => (byte)i).ToArray());
        using var stream = new SegmentedStream([new MemorySegment(new byte[] { 200, 201 }), new FileSegment(path, 10, 5), new MemorySegment(Array.Empty<byte>()), new FileSegment(path, 50, 3)]);

        var all = new byte[20];
        var read = stream.Read(all, 0, all.Length);
        stream.Seek(-4, SeekOrigin.End);
        var tail = new byte[4];
        var tailRead = stream.Read(tail, 0, 4);
        stream.Seek(1, SeekOrigin.Begin);
        stream.Seek(2, SeekOrigin.Current);
        var middle = stream.ReadByte();

        Assert.Equal(10, stream.Length);
        Assert.Equal(10, read);
        Assert.Equal(new byte[] { 200, 201, 10, 11, 12, 13, 14, 50, 51, 52 }, all[..10]);
        Assert.Equal(4, tailRead);
        Assert.Equal(new byte[] { 14, 50, 51, 52 }, tail);
        Assert.Equal(11, middle);
        Assert.True(stream.CanRead && stream.CanSeek && !stream.CanWrite);
        Assert.Throws<NotSupportedException>(() => stream.Write([1], 0, 1));
        Assert.Throws<NotSupportedException>(() => stream.SetLength(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => stream.Position = -1);
        stream.Flush();
    }

    [Fact]
    public async Task Segmented_stream_fails_when_a_file_is_shorter_than_recorded()
    {
        var path = directory.Combine("short.bin");
        await File.WriteAllBytesAsync(path, new byte[5], TestContext.Current.CancellationToken);
        await using var stream = new SegmentedStream([new FileSegment(path, 0, 50)]);

        await Assert.ThrowsAsync<IOException>(async () => await stream.ReadExactlyAsync(new byte[50], TestContext.Current.CancellationToken));
        stream.Position = 10;
        Assert.Throws<IOException>(() => stream.Read(new byte[5], 0, 5));
    }

    public void Dispose() => directory.Dispose();

    private static List<ZipEntrySource> Entries(int count) =>
    [
        .. Enumerable.Range(0, count).Select(i =>
        {
            var data = Encoding.UTF8.GetBytes(new string((char)('a' + i), 60 + (i * 10)));
            return new ZipEntrySource(i == 0 ? "manifest.json" : $"audio/00{i}-tráck.mp3", Crc.Compute(data), Modified, new MemorySegment(data));
        }),
    ];

    private static byte[] Read(ZipLayout layout)
    {
        using var stream = new SegmentedStream(layout.Segments);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static async Task AssertReadsBackAsync(byte[] bytes, List<ZipEntrySource> entries)
    {
        await using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.Equal(entries.Select(e => e.Name), zip.Entries.Select(e => e.FullName));
        foreach (var (entry, source) in zip.Entries.Zip(entries))
        {
            await using var content = await entry.OpenAsync(TestContext.Current.CancellationToken);
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy, TestContext.Current.CancellationToken);
            Assert.Equal(((MemorySegment)source.Data).Data.ToArray(), copy.ToArray());
            Assert.Equal(source.Crc, entry.Crc32);
            Assert.Equal(Modified.UtcDateTime, DateTime.SpecifyKind(entry.LastWriteTime.DateTime, DateTimeKind.Utc));
        }
    }

    private static byte[] Signature(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static IEnumerable<byte[]> Windows(byte[] bytes) =>
        Enumerable.Range(0, bytes.Length - 3).Select(i => bytes[i..(i + 4)]);
}
