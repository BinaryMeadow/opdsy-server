using System.Buffers.Binary;
using System.Text;

namespace Opdsy.Server.Metadata.Mobi;

internal sealed class MobiFile
{
    public const int PalmHeaderLength = 78;
    public const int MaxRecordZeroLength = 4 * 1024 * 1024;
    public const int NoImage = -1;

    private const int MobiHeaderOffset = 16;
    private readonly Stream stream;
    private readonly FormatLimits limits;
    private readonly long[] recordOffsets;

    private MobiFile(Stream stream, FormatLimits limits, long[] recordOffsets, byte[] recordZero, string palmName)
    {
        this.stream = stream;
        this.limits = limits;
        this.recordOffsets = recordOffsets;
        PalmName = palmName;
        Parse(recordZero);
    }

    public string PalmName { get; }

    public string? FullName { get; private set; }

    public int Locale { get; private set; }

    public int FirstImageIndex { get; private set; } = NoImage;

    public Encoding TextEncoding { get; private set; } = Encoding.UTF8;

    public int Compression { get; private set; }

    public long TextLength { get; private set; }

    public int TextRecordCount { get; private set; }

    public int Encryption { get; private set; }

    public uint Version { get; private set; }

    public int ExtraDataFlags { get; private set; }

    public int RecordCount => recordOffsets.Length;

    public List<(uint Type, byte[] Data)> Exth { get; } = [];

    public static MobiFile Open(Stream stream, FormatLimits limits)
    {
        var header = ReadExactly(stream, 0, PalmHeaderLength);
        if (Encoding.ASCII.GetString(header, 60, 8) != "BOOKMOBI")
        {
            throw new InvalidBookException("The file is not a MOBI book.");
        }

        var count = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(76));
        if (count == 0)
        {
            throw new InvalidBookException("The MOBI file has no records.");
        }

        var list = ReadExactly(stream, PalmHeaderLength, count * 8);
        var offsets = new long[count];
        for (var i = 0; i < count; i++)
        {
            offsets[i] = BinaryPrimitives.ReadUInt32BigEndian(list.AsSpan(i * 8));
            if (offsets[i] >= stream.Length || (i > 0 && offsets[i] < offsets[i - 1]))
            {
                throw new InvalidBookException("The MOBI record table is corrupt.");
            }
        }

        var zeroLength = (int)Math.Min(RecordLength(offsets, 0, stream.Length), MaxRecordZeroLength);
        var recordZero = ReadExactly(stream, offsets[0], zeroLength);
        var name = Encoding.ASCII.GetString(header, 0, 32).Split('\0')[0];
        return new MobiFile(stream, limits, offsets, recordZero, name);
    }

    public byte[]? ReadCover()
    {
        var offset = UInt(201) ?? UInt(202);
        if (FirstImageIndex == NoImage || offset is null)
        {
            return null;
        }

        var index = (long)FirstImageIndex + offset.Value;
        if (index >= recordOffsets.Length)
        {
            return null;
        }

        var length = RecordLength(recordOffsets, (int)index, stream.Length);
        if (length <= 0 || length > limits.MaxCoverBytes)
        {
            return null;
        }

        var data = ReadExactly(stream, recordOffsets[index], (int)length);
        return IsImage(data) ? data : null;
    }

    public byte[]? ReadRecord(long index, long maxLength)
    {
        if (index <= 0 || index >= recordOffsets.Length)
        {
            return null;
        }

        var length = RecordLength(recordOffsets, (int)index, stream.Length);
        return length <= 0 || length > maxLength ? null : ReadExactly(stream, recordOffsets[index], (int)length);
    }

    public string? Text(uint type) => Texts(type).FirstOrDefault();

    public IEnumerable<string> Texts(uint type) =>
        Exth.Where(e => e.Type == type).Select(e => BookFiles.Trim(TextEncoding.GetString(e.Data).TrimEnd('\0'))).OfType<string>();

    public uint? UInt(uint type)
    {
        var record = Exth.FirstOrDefault(e => e.Type == type);
        return record.Data is { Length: 4 } data ? BinaryPrimitives.ReadUInt32BigEndian(data) : null;
    }

    private static long RecordLength(long[] offsets, int index, long fileLength) =>
        (index + 1 < offsets.Length ? offsets[index + 1] : fileLength) - offsets[index];

    private static bool IsImage(byte[] data) =>
        data.Length > 4 && ((data[0] == 0xFF && data[1] == 0xD8) || (data[0] == 0x89 && data[1] == 0x50) || (data[0] == 0x47 && data[1] == 0x49));

    private static byte[] ReadExactly(Stream stream, long offset, int length)
    {
        if (offset < 0 || length < 0 || offset + length > stream.Length)
        {
            throw new InvalidBookException("The MOBI file is truncated.");
        }

        var buffer = new byte[length];
        stream.Position = offset;
        stream.ReadExactly(buffer);
        return buffer;
    }

    private void Parse(byte[] record)
    {
        if (record.Length < MobiHeaderOffset + 8 || Encoding.ASCII.GetString(record, MobiHeaderOffset, 4) != "MOBI")
        {
            throw new InvalidBookException("The MOBI header is missing.");
        }

        var headerLength = (int)BinaryPrimitives.ReadUInt32BigEndian(record.AsSpan(MobiHeaderOffset + 4));
        Compression = BinaryPrimitives.ReadUInt16BigEndian(record);
        TextLength = BinaryPrimitives.ReadUInt32BigEndian(record.AsSpan(4));
        TextRecordCount = BinaryPrimitives.ReadUInt16BigEndian(record.AsSpan(8));
        Encryption = BinaryPrimitives.ReadUInt16BigEndian(record.AsSpan(12));
        Version = Field(record, 0x24) ?? 0;
        ExtraDataFlags = headerLength >= 0xE4 && record.Length >= MobiHeaderOffset + 0xE4 ? BinaryPrimitives.ReadUInt16BigEndian(record.AsSpan(MobiHeaderOffset + 0xE2)) : 0;
        TextEncoding = Field(record, 0x1C) == 1252 ? Windows1252() : Encoding.UTF8;
        Locale = (int)(Field(record, 0x5C) ?? 0);
        FirstImageIndex = Field(record, 0x6C) is { } first and < int.MaxValue ? (int)first : NoImage;
        FullName = ReadFullName(record);
        if ((Field(record, 0x80) & 0x40) != 0)
        {
            ParseExth(record, MobiHeaderOffset + headerLength);
        }
    }

    private string? ReadFullName(byte[] record)
    {
        if (Field(record, 0x54) is not { } offset || Field(record, 0x58) is not { } length || (long)offset + length > record.Length || length == 0)
        {
            return null;
        }

        return BookFiles.Trim(TextEncoding.GetString(record, (int)offset, (int)length));
    }

    private void ParseExth(byte[] record, int start)
    {
        if (start < 0 || start + 12 > record.Length || Encoding.ASCII.GetString(record, start, 4) != "EXTH")
        {
            return;
        }

        var count = BinaryPrimitives.ReadUInt32BigEndian(record.AsSpan(start + 8));
        var position = start + 12;
        for (var i = 0; i < count && position + 8 <= record.Length; i++)
        {
            var type = BinaryPrimitives.ReadUInt32BigEndian(record.AsSpan(position));
            var length = BinaryPrimitives.ReadUInt32BigEndian(record.AsSpan(position + 4));
            if (length < 8 || position + length > record.Length)
            {
                break;
            }

            Exth.Add((type, record.AsSpan(position + 8, (int)length - 8).ToArray()));
            position += (int)length;
        }
    }

    private static uint? Field(byte[] record, int offset) =>
        offset + 4 <= record.Length ? BinaryPrimitives.ReadUInt32BigEndian(record.AsSpan(offset)) : null;

    private static Encoding Windows1252() =>
        CodePagesEncodingProvider.Instance.GetEncoding(1252) ?? Encoding.Latin1;
}
