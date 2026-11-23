using System.Buffers.Binary;
using System.Text;

namespace Opdsy.Server.Testing;

public sealed class MobiBuilder
{
    private const int MobiHeaderLength = 232;

    public string PalmName { get; set; } = "Test_Mobi";
    public string FullName { get; set; } = "A Mobi Book";
    public List<(uint Type, string Value)> Exth { get; } = [];
    public byte[]? Cover { get; set; }
    public uint Locale { get; set; } = 0x0809;
    public string Text { get; set; } = "Hello from a MOBI book.";
    public bool Compress { get; set; }
    public bool TrailingEntries { get; set; }
    public ushort Encryption { get; set; }
    public uint Version { get; set; } = 6;

    public static MobiBuilder Standard()
    {
        var builder = new MobiBuilder { Cover = TestImages.Jpeg(200, 300) };
        builder.Exth.Add((100, "Mo Writer"));
        builder.Exth.Add((101, "Kindle Press"));
        builder.Exth.Add((103, "<p>A <b>bold</b> tale.</p>"));
        builder.Exth.Add((104, "9780000000002"));
        builder.Exth.Add((105, "Mystery; Crime"));
        builder.Exth.Add((106, "2019-05-06"));
        builder.Exth.Add((503, "The Updated Title"));
        return builder;
    }

    public string WriteTo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, Build());
        return path;
    }

    public byte[] Build()
    {
        var text = Encoding.UTF8.GetBytes(Text);
        var chunks = text.Chunk(4096).Select(TextRecord).ToList();
        var records = new List<byte[]> { RecordZero(text.Length, chunks.Count, chunks.Count + 1) };
        records.AddRange(chunks);
        if (Cover is not null)
        {
            records.Add(Cover);
        }

        var headerLength = 78 + (records.Count * 8) + 2;
        var output = new byte[headerLength + records.Sum(r => r.Length)];
        Encoding.ASCII.GetBytes(PalmName.Length > 31 ? PalmName[..31] : PalmName).CopyTo(output, 0);
        Encoding.ASCII.GetBytes("BOOKMOBI").CopyTo(output, 60);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(76), (ushort)records.Count);
        var offset = headerLength;
        for (var i = 0; i < records.Count; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(78 + (i * 8)), (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(78 + (i * 8) + 4), (uint)(i * 2));
            records[i].CopyTo(output, offset);
            offset += records[i].Length;
        }

        return output;
    }

    private byte[] TextRecord(byte[] chunk)
    {
        var data = Compress ? PalmDoc(chunk) : chunk;
        return TrailingEntries ? [.. data, 0x00, 0x81] : data;
    }

    private static byte[] PalmDoc(byte[] chunk)
    {
        var output = new List<byte>();
        foreach (var block in chunk.Chunk(8))
        {
            output.Add((byte)block.Length);
            output.AddRange(block);
        }

        return [.. output];
    }

    private byte[] RecordZero(int textLength, int textRecords, int firstImage)
    {
        var exth = BuildExth();
        var name = Encoding.UTF8.GetBytes(FullName);
        var nameOffset = 16 + MobiHeaderLength + exth.Length;
        var record = new byte[nameOffset + name.Length + 4];
        BinaryPrimitives.WriteUInt16BigEndian(record.AsSpan(0), (ushort)(Compress ? 2 : 1));
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(4), (uint)textLength);
        BinaryPrimitives.WriteUInt16BigEndian(record.AsSpan(8), (ushort)textRecords);
        BinaryPrimitives.WriteUInt16BigEndian(record.AsSpan(10), 4096);
        BinaryPrimitives.WriteUInt16BigEndian(record.AsSpan(12), Encryption);
        Encoding.ASCII.GetBytes("MOBI").CopyTo(record, 16);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(20), MobiHeaderLength);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(24), 2);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x24), Version);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x1C), 65001);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x54), (uint)nameOffset);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x58), (uint)name.Length);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x5C), Locale);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x6C), Cover is null ? uint.MaxValue : (uint)firstImage);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x80), exth.Length > 0 ? 0x40u : 0u);
        BinaryPrimitives.WriteUInt16BigEndian(record.AsSpan(16 + 0xE2), (ushort)(TrailingEntries ? 3 : 0));
        exth.CopyTo(record, 16 + MobiHeaderLength);
        name.CopyTo(record, nameOffset);
        return record;
    }

    private byte[] BuildExth()
    {
        var items = Exth.Select(e => (e.Type, Data: Encoding.UTF8.GetBytes(e.Value))).ToList();
        if (Cover is not null)
        {
            var zero = new byte[4];
            items.Add((201, zero));
        }

        if (items.Count == 0)
        {
            return [];
        }

        var length = 12 + items.Sum(i => 8 + i.Data.Length);
        var padded = (length + 3) & ~3;
        var exth = new byte[padded];
        Encoding.ASCII.GetBytes("EXTH").CopyTo(exth, 0);
        BinaryPrimitives.WriteUInt32BigEndian(exth.AsSpan(4), (uint)length);
        BinaryPrimitives.WriteUInt32BigEndian(exth.AsSpan(8), (uint)items.Count);
        var position = 12;
        foreach (var (type, data) in items)
        {
            BinaryPrimitives.WriteUInt32BigEndian(exth.AsSpan(position), type);
            BinaryPrimitives.WriteUInt32BigEndian(exth.AsSpan(position + 4), (uint)(8 + data.Length));
            data.CopyTo(exth, position + 8);
            position += 8 + data.Length;
        }

        return exth;
    }
}
