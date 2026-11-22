using System.Buffers.Binary;
using System.Text;

namespace Opdsy.Server.Testing;

public sealed class M4bBuilder
{
    private const int SampleRate = 44100;
    private const int SampleSize = 16;

    public string? Title { get; set; }
    public string? Album { get; set; }
    public string? Artist { get; set; }
    public int? TrackNumber { get; set; }
    public double DurationSeconds { get; set; } = 60;
    public int DataLength { get; set; } = 4096;
    public List<(string Title, double Start)> Chapters { get; } = [];

    public string WriteTo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, Build());
        return path;
    }

    public byte[] Build()
    {
        var ftyp = Atom("ftyp", Ascii("M4B "), U32(0), Ascii("M4B "), Ascii("mp42"), Ascii("isom"));
        var data = new byte[DataLength];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(i * 31 + 7);
        }

        var moovLength = Moov(0).Length;
        var dataOffset = ftyp.Length + moovLength + 8;
        var moov = Moov((uint)dataOffset);
        return [.. ftyp, .. moov, .. Atom("mdat", data)];
    }

    private byte[] Moov(uint dataOffset)
    {
        var durationMs = (uint)Math.Round(DurationSeconds * 1000);
        var samples = (uint)Math.Max(1, DataLength / SampleSize);
        var units = (uint)Math.Round(DurationSeconds * SampleRate);
        var mvhd = Atom("mvhd", U32(0), U32(0), U32(0), U32(1000), U32(durationMs), U32(0x00010000), U16(0x0100), new byte[10], Matrix(), new byte[24], U32(2));
        var tkhd = Atom("tkhd", U32(7), U32(0), U32(0), U32(1), U32(0), U32(durationMs), new byte[8], U16(0), U16(0), U16(0x0100), U16(0), Matrix(), U32(0), U32(0));
        var mdhd = Atom("mdhd", U32(0), U32(0), U32(0), U32(SampleRate), U32(units), U16(0x55C4), U16(0));
        var hdlr = Atom("hdlr", U32(0), U32(0), Ascii("soun"), new byte[12], [0]);
        var smhd = Atom("smhd", U32(0), U16(0), U16(0));
        var dinf = Atom("dinf", Atom("dref", U32(0), U32(1), Atom("url ", U32(1))));
        var mp4a = Atom("mp4a", new byte[6], U16(1), new byte[8], U16(2), U16(16), U16(0), U16(0), U32((uint)SampleRate << 16));
        var stbl = Atom(
            "stbl",
            Atom("stsd", U32(0), U32(1), mp4a),
            Atom("stts", U32(0), U32(1), U32(samples), U32(Math.Max(1, units / samples))),
            Atom("stsc", U32(0), U32(1), U32(1), U32(samples), U32(1)),
            Atom("stsz", U32(0), U32(SampleSize), U32(samples)),
            Atom("stco", U32(0), U32(1), U32(dataOffset)));
        var trak = Atom("trak", tkhd, Atom("mdia", mdhd, hdlr, Atom("minf", smhd, dinf, stbl)));
        return Atom("moov", mvhd, trak, Atom("udta", Chpl(), Meta()));
    }

    private byte[] Chpl()
    {
        var parts = new List<byte[]> { U32(0x01000000), new byte[] { 0 }, U32((uint)Chapters.Count) };
        foreach (var (title, start) in Chapters)
        {
            var text = Encoding.UTF8.GetBytes(title);
            var ticks = new byte[8];
            BinaryPrimitives.WriteInt64BigEndian(ticks, (long)Math.Round(start * 10_000_000));
            parts.Add(ticks);
            parts.Add([(byte)text.Length]);
            parts.Add(text);
        }

        return Atom("chpl", [.. parts]);
    }

    private byte[] Meta()
    {
        var items = new List<byte[]>();
        AddItem(items, "nam", Title);
        AddItem(items, "ART", Artist);
        AddItem(items, "alb", Album);
        if (TrackNumber is { } number)
        {
            var trkn = Atom("data", U32(0), U32(0), U16(0), U16((ushort)number), U16(0), U16(0));
            items.Add([.. U32((uint)(8 + trkn.Length)), .. Ascii("trkn"), .. trkn]);
        }
        var hdlr = Atom("hdlr", U32(0), U32(0), Ascii("mdir"), Ascii("appl"), U32(0), U32(0), [0]);
        return Atom("meta", U32(0), hdlr, Atom("ilst", [.. items]));
    }

    private static void AddItem(List<byte[]> items, string key, string? value)
    {
        if (value is null)
        {
            return;
        }

        var name = new byte[] { 0xA9, (byte)key[0], (byte)key[1], (byte)key[2] };
        var data = Atom("data", U32(1), U32(0), Encoding.UTF8.GetBytes(value));
        items.Add([.. U32((uint)(8 + data.Length)), .. name, .. data]);
    }

    private static byte[] Matrix() =>
        [.. U32(0x00010000), .. U32(0), .. U32(0), .. U32(0), .. U32(0x00010000), .. U32(0), .. U32(0), .. U32(0), .. U32(0x40000000)];

    private static byte[] Atom(string type, params byte[][] parts)
    {
        var body = parts.SelectMany(p => p).ToArray();
        return [.. U32((uint)(8 + body.Length)), .. Ascii(type), .. body];
    }

    private static byte[] Ascii(string value) => Encoding.ASCII.GetBytes(value);

    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] U16(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        return bytes;
    }
}
