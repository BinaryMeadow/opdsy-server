using System.Buffers.Binary;
using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using SharpCompress.Common;
using SharpCompress.Writers;

namespace Opdsy.Server.Testing;

public enum ComicFormat
{
    Zip,
    Rar,
    SevenZip,
    Tar,
}

public sealed class ComicBuilder
{
    public ComicFormat Format { get; set; } = ComicFormat.Zip;
    public List<(string Name, byte[] Data)> Entries { get; } = [];
    public string? ComicInfo { get; set; }

    public bool Solid { get; set; }

    public static ComicBuilder WithPages(ComicFormat format, params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var builder = new ComicBuilder { Format = format };
        var index = 0;
        foreach (var name in names)
        {
            builder.Entries.Add((name, TestImages.Png(40 + index, 60 + index)));
            index++;
        }

        return builder;
    }

    public static string ComicInfoXml(string title, string series, string number, string writer, string summary) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <ComicInfo xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
          <Title>{title}</Title>
          <Series>{series}</Series>
          <Number>{number}</Number>
          <Summary>{summary}</Summary>
          <Year>2021</Year>
          <Month>3</Month>
          <Day>14</Day>
          <Writer>{writer}</Writer>
          <Penciller>Penny Pencil</Penciller>
          <Inker>Ivan Ink</Inker>
          <Colorist>Cora Colour</Colorist>
          <Letterer>Liam Letter</Letterer>
          <CoverArtist>Carl Cover</CoverArtist>
          <Publisher>Panel House</Publisher>
          <Genre>Adventure, Fantasy</Genre>
          <LanguageISO>en</LanguageISO>
          <StoryArc>The Long Arc</StoryArc>
          <StoryArcNumber>2</StoryArcNumber>
          <SeriesGroup>Heroes</SeriesGroup>
          <Manga>YesAndRightToLeft</Manga>
          <PageCount>3</PageCount>
        </ComicInfo>
        """;

    public string WriteTo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, Build());
        return path;
    }

    public byte[] Build()
    {
        var entries = new List<(string Name, byte[] Data)>(Entries);
        if (ComicInfo is not null)
        {
            entries.Add(("ComicInfo.xml", Encoding.UTF8.GetBytes(ComicInfo)));
        }

        return Format switch
        {
            ComicFormat.Zip => Zip(entries),
            ComicFormat.Tar => Tar(entries),
            ComicFormat.SevenZip => SevenZip(entries),
            _ => Rar.Stored(entries, Solid),
        };
    }

    public static byte[] Zip(IEnumerable<(string Name, byte[] Data)> entries, CompressionLevel level = CompressionLevel.Optimal)
    {
        ArgumentNullException.ThrowIfNull(entries);
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, data) in entries)
            {
                using var stream = zip.CreateEntry(name, level).Open();
                stream.Write(data);
            }
        }

        return output.ToArray();
    }

    private static byte[] Tar(IEnumerable<(string Name, byte[] Data)> entries)
    {
        using var output = new MemoryStream();
        using (var writer = new TarWriter(output, TarEntryFormat.Ustar, leaveOpen: true))
        {
            foreach (var (name, data) in entries)
            {
                var entry = new UstarTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(data) };
                writer.WriteEntry(entry);
            }
        }

        return output.ToArray();
    }

    private static byte[] SevenZip(IEnumerable<(string Name, byte[] Data)> entries)
    {
        using var output = new MemoryStream();
        using (var writer = WriterFactory.OpenWriter(output, ArchiveType.SevenZip, new WriterOptions(CompressionType.LZMA) { LeaveStreamOpen = true }))
        {
            foreach (var (name, data) in entries)
            {
                using var source = new MemoryStream(data);
                writer.Write(name, source, DateTime.UnixEpoch);
            }
        }

        return output.ToArray();
    }

    private static class Rar
    {
        private static readonly byte[] Marker = [0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00];

        public static byte[] Stored(IEnumerable<(string Name, byte[] Data)> entries, bool solid)
        {
            using var output = new MemoryStream();
            output.Write(Marker);
            output.Write(Block(0x73, solid ? (ushort)0x0008 : (ushort)0x0000, new byte[6]));
            var first = true;
            foreach (var (name, data) in entries)
            {
                var nameBytes = Encoding.ASCII.GetBytes(name.Replace('/', '\\'));
                var body = new byte[25 + nameBytes.Length];
                BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(0), (uint)data.Length);
                BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4), (uint)data.Length);
                body[8] = 2;
                BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(9), Crc32(data));
                BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(13), 0x00210000);
                body[17] = 20;
                body[18] = 0x30;
                BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(19), (ushort)nameBytes.Length);
                BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(21), 0x20);
                nameBytes.CopyTo(body, 25);
                output.Write(Block(0x74, solid && !first ? (ushort)0x8010 : (ushort)0x8000, body));
                first = false;
                output.Write(data);
            }

            output.Write(Block(0x7B, 0x4000, []));
            return output.ToArray();
        }

        private static byte[] Block(byte type, ushort flags, byte[] body)
        {
            var block = new byte[7 + body.Length];
            block[2] = type;
            BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(3), flags);
            BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(5), (ushort)block.Length);
            body.CopyTo(block, 7);
            BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(0), (ushort)(Crc32(block.AsSpan(2)) & 0xFFFF));
            return block;
        }
    }

    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
