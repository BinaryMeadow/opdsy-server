using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace Opdsy.Server.Opds.Packaging;

internal sealed record ZipEntrySource(string Name, uint Crc, DateTimeOffset Modified, StreamSegment Data);

internal readonly record struct ZipLimits(long MaxSize, int MaxEntries)
{
    public static ZipLimits Standard => new(uint.MaxValue, ushort.MaxValue);
}

internal sealed record ZipLayout(IReadOnlyList<StreamSegment> Segments, long Length, bool Zip64);

internal static class ZipPackageWriter
{
    public const int LocalHeaderLength = 30;
    public const int CentralHeaderLength = 46;
    public const int EndRecordLength = 22;
    public const int Zip64EndRecordLength = 56;
    public const int Zip64LocatorLength = 20;
    public const int Zip64LocalExtraLength = 20;

    private const uint LocalSignature = 0x04034B50;
    private const uint CentralSignature = 0x02014B50;
    private const uint EndSignature = 0x06054B50;
    private const uint Zip64EndSignature = 0x06064B50;
    private const uint Zip64LocatorSignature = 0x07064B50;
    private const ushort Zip64ExtraId = 0x0001;
    private const ushort Utf8Flag = 0x0800;
    private const ushort Stored = 0;
    private const ushort DefaultVersion = 20;
    private const ushort Zip64Version = 45;

    public static ZipLayout Build(IReadOnlyList<ZipEntrySource> entries) => Build(entries, ZipLimits.Standard);

    public static ZipLayout Build(IReadOnlyList<ZipEntrySource> entries, ZipLimits limits)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var segments = new List<StreamSegment>(entries.Count * 2 + 2);
        var central = new ByteWriter();
        var zip64 = false;
        long offset = 0;
        foreach (var entry in entries)
        {
            var name = Encoding.UTF8.GetBytes(entry.Name);
            var bigSize = entry.Data.Length >= limits.MaxSize;
            var bigOffset = offset >= limits.MaxSize;
            zip64 |= bigSize || bigOffset;
            var local = LocalHeader(entry, name, bigSize, bigOffset);
            segments.Add(new MemorySegment(local));
            segments.Add(entry.Data);
            WriteCentral(central, entry, name, offset, bigSize, bigOffset);
            offset += local.Length + entry.Data.Length;
        }

        var directoryOffset = offset;
        var directorySize = central.Length;
        var needsZip64End = entries.Count >= limits.MaxEntries || directorySize >= limits.MaxSize || directoryOffset >= limits.MaxSize;
        var end = new ByteWriter();
        if (needsZip64End)
        {
            WriteZip64End(end, entries.Count, directorySize, directoryOffset);
        }

        WriteEnd(end, entries.Count, directorySize, directoryOffset, limits);
        segments.Add(new MemorySegment(central.ToArray()));
        segments.Add(new MemorySegment(end.ToArray()));
        return new ZipLayout(segments, directoryOffset + directorySize + end.Length, zip64 || needsZip64End);
    }

    public static long LocalHeaderSize(string name, long size) =>
        LocalHeaderLength + Encoding.UTF8.GetByteCount(name) + (size >= uint.MaxValue ? Zip64LocalExtraLength : 0);

    internal static (ushort Time, ushort Date) DosDateTime(DateTimeOffset value)
    {
        var time = value.UtcDateTime;
        if (time.Year < 1980)
        {
            return (0, (1 << 5) | 1);
        }

        if (time.Year > 2107)
        {
            time = new DateTime(2107, 12, 31, 23, 59, 58, DateTimeKind.Utc);
        }

        return ((ushort)((time.Hour << 11) | (time.Minute << 5) | (time.Second / 2)), (ushort)(((time.Year - 1980) << 9) | (time.Month << 5) | time.Day));
    }

    private static byte[] LocalHeader(ZipEntrySource entry, byte[] name, bool bigSize, bool bigOffset)
    {
        var (time, date) = DosDateTime(entry.Modified);
        var size = entry.Data.Length;
        var writer = new ByteWriter()
            .U32(LocalSignature)
            .U16(bigSize || bigOffset ? Zip64Version : DefaultVersion)
            .U16(Utf8Flag)
            .U16(Stored)
            .U16(time)
            .U16(date)
            .U32(entry.Crc)
            .U32(bigSize ? uint.MaxValue : (uint)size)
            .U32(bigSize ? uint.MaxValue : (uint)size)
            .U16(name.Length)
            .U16(bigSize ? Zip64LocalExtraLength : 0)
            .Bytes(name);
        if (bigSize)
        {
            writer.U16(Zip64ExtraId).U16(16).U64(size).U64(size);
        }

        return writer.ToArray();
    }

    private static void WriteCentral(ByteWriter central, ZipEntrySource entry, byte[] name, long offset, bool bigSize, bool bigOffset)
    {
        var (time, date) = DosDateTime(entry.Modified);
        var size = entry.Data.Length;
        var extraData = (bigSize ? 16 : 0) + (bigOffset ? 8 : 0);
        central
            .U32(CentralSignature)
            .U16(Zip64Version)
            .U16(bigSize || bigOffset ? Zip64Version : DefaultVersion)
            .U16(Utf8Flag)
            .U16(Stored)
            .U16(time)
            .U16(date)
            .U32(entry.Crc)
            .U32(bigSize ? uint.MaxValue : (uint)size)
            .U32(bigSize ? uint.MaxValue : (uint)size)
            .U16(name.Length)
            .U16(extraData > 0 ? extraData + 4 : 0)
            .U16(0)
            .U16(0)
            .U16(0)
            .U32(0)
            .U32(bigOffset ? uint.MaxValue : (uint)offset)
            .Bytes(name);
        if (extraData == 0)
        {
            return;
        }

        central.U16(Zip64ExtraId).U16(extraData);
        if (bigSize)
        {
            central.U64(size).U64(size);
        }

        if (bigOffset)
        {
            central.U64(offset);
        }
    }

    private static void WriteZip64End(ByteWriter end, int count, long directorySize, long directoryOffset)
    {
        var recordOffset = directoryOffset + directorySize;
        end.U32(Zip64EndSignature)
            .U64(Zip64EndRecordLength - 12)
            .U16(Zip64Version)
            .U16(Zip64Version)
            .U32(0)
            .U32(0)
            .U64(count)
            .U64(count)
            .U64(directorySize)
            .U64(directoryOffset);
        end.U32(Zip64LocatorSignature)
            .U32(0)
            .U64(recordOffset)
            .U32(1);
    }

    private static void WriteEnd(ByteWriter end, int count, long directorySize, long directoryOffset, ZipLimits limits)
    {
        var entries = count >= limits.MaxEntries ? ushort.MaxValue : count;
        end.U32(EndSignature)
            .U16(0)
            .U16(0)
            .U16(entries)
            .U16(entries)
            .U32(directorySize >= limits.MaxSize ? uint.MaxValue : (uint)directorySize)
            .U32(directoryOffset >= limits.MaxSize ? uint.MaxValue : (uint)directoryOffset)
            .U16(0);
    }

    private sealed class ByteWriter
    {
        private readonly ArrayBufferWriter<byte> stream = new();

        public long Length => stream.WrittenCount;

        public ByteWriter U16(int value)
        {
            Span<byte> buffer = stackalloc byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(buffer, (ushort)value);
            stream.Write((ReadOnlySpan<byte>)buffer);
            return this;
        }

        public ByteWriter U32(uint value)
        {
            Span<byte> buffer = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
            stream.Write((ReadOnlySpan<byte>)buffer);
            return this;
        }

        public ByteWriter U64(long value)
        {
            Span<byte> buffer = stackalloc byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(buffer, (ulong)value);
            stream.Write((ReadOnlySpan<byte>)buffer);
            return this;
        }

        public ByteWriter Bytes(byte[] value)
        {
            stream.Write((ReadOnlySpan<byte>)value);
            return this;
        }

        public byte[] ToArray() => stream.WrittenSpan.ToArray();
    }
}
