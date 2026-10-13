using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

var root = args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal) ? args[0] : "artifacts/sample-library";
var fiction = Path.Combine(root, "fiction");
var nonFiction = Path.Combine(root, "non-fiction");
Directory.CreateDirectory(fiction);
Directory.CreateDirectory(nonFiction);

string[] authors = ["Ada Quill", "Bram Fennick", "Cora Lindqvist", "Dev Okafor", "Esme Hartwell", "Florin Dumas"];
string[] tags = ["Adventure", "Mystery", "Science Fiction", "History", "Poetry"];
string[] series = ["The Lantern Cycle", "Harbour Tales", "Clockwork Skies"];

for (var i = 1; i <= 55; i++)
{
    var book = new SampleBook(
        $"Fiction Volume {i:D2}",
        authors[i % authors.Length],
        i % 7 == 0 ? "fr" : "en",
        [tags[i % 3], tags[(i + 1) % 3]],
        i % 4 == 0 ? null : (series[i % series.Length], i),
        i % 5 != 0);
    File.WriteAllBytes(Path.Combine(fiction, $"fiction-{i:D2}.epub"), SampleEpub.Build(book, i));
}

for (var i = 1; i <= 5; i++)
{
    var book = new SampleBook($"Field Notes {i}", authors[(i + 2) % authors.Length], "en", [tags[3 + (i % 2)]], null, true);
    File.WriteAllBytes(Path.Combine(nonFiction, $"field-notes-{i}.epub"), SampleEpub.Build(book, 100 + i));
}

var formats = Path.Combine(nonFiction, "formats");
var written = SampleFormats.WriteAll(formats);
Console.WriteLine($"Wrote 60 sample EPUBs and {written} publications in other formats to {Path.GetFullPath(root)}.");
var bulkIndex = Array.IndexOf(args, "--bulk");
if (bulkIndex >= 0)
{
    if (bulkIndex + 1 >= args.Length || !int.TryParse(args[bulkIndex + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var bulk) || bulk < 1 || bulk > 1_000_000)
    {
        Console.Error.WriteLine("--bulk needs a count from 1 to 1000000.");
        return 2;
    }

    var (books, comics) = SampleBulk.Write(root, bulk);
    Console.WriteLine($"Wrote {books} bulk EPUBs to {Path.GetFullPath(Path.Combine(root, "bulk"))} and {comics} bulk CBZ comics to {Path.GetFullPath(Path.Combine(root, "comics"))}.");
}

return 0;

internal sealed record SampleBook(string Title, string Author, string Language, string[] Subjects, (string Name, int Index)? Series, bool HasCover);

internal static class SampleEpub
{
    private const string Container = """
        <?xml version="1.0" encoding="UTF-8"?>
        <container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
          <rootfiles>
            <rootfile full-path="OEBPS/content.opf" media-type="application/oebps-package+xml"/>
          </rootfiles>
        </container>
        """;

    public static byte[] Build(SampleBook book, int seed, byte[]? cover = null)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "mimetype", Encoding.ASCII.GetBytes("application/epub+zip"), CompressionLevel.NoCompression);
            Add(zip, "META-INF/container.xml", Encoding.UTF8.GetBytes(Container));
            Add(zip, "OEBPS/content.opf", Encoding.UTF8.GetBytes(Opf(book, seed)));
            Add(zip, "OEBPS/toc.ncx", Encoding.UTF8.GetBytes(Ncx(seed)));
            Add(zip, "OEBPS/chapter1.xhtml", Encoding.UTF8.GetBytes(Chapter(book)));
            if (book.HasCover)
            {
                Add(zip, "OEBPS/images/cover.png", cover ?? SamplePng.Solid(600, 900, (byte)(seed * 37), (byte)(seed * 59), (byte)(seed * 83)));
            }
        }

        return output.ToArray();
    }

    private static string Opf(SampleBook book, int seed)
    {
        var metadata = new StringBuilder();
        metadata.AppendLine(CultureInfo.InvariantCulture, $"    <dc:title>{X(book.Title)}</dc:title>");
        var parts = book.Author.Split(' ', 2);
        metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <dc:creator opf:role="aut" opf:file-as="{X(parts[1])}, {X(parts[0])}">{X(book.Author)}</dc:creator>""");
        metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <dc:identifier id="bookid">urn:uuid:{new Guid(seed, (short)0, (short)0, new byte[8])}</dc:identifier>""");
        metadata.AppendLine(CultureInfo.InvariantCulture, $"    <dc:language>{book.Language}</dc:language>");
        metadata.AppendLine("    <dc:publisher>Sample Press</dc:publisher>");
        metadata.AppendLine(CultureInfo.InvariantCulture, $"    <dc:date>{2000 + (seed % 20)}-01-15</dc:date>");
        metadata.AppendLine(CultureInfo.InvariantCulture, $"    <dc:description>A generated sample publication number {seed}.</dc:description>");
        foreach (var subject in book.Subjects)
        {
            metadata.AppendLine(CultureInfo.InvariantCulture, $"    <dc:subject>{X(subject)}</dc:subject>");
        }

        if (book.Series is { } series)
        {
            metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <meta name="calibre:series" content="{X(series.Name)}"/>""");
            metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <meta name="calibre:series_index" content="{series.Index}"/>""");
        }

        if (book.HasCover)
        {
            metadata.AppendLine("""    <meta name="cover" content="cover-image"/>""");
        }

        if (seed > 100)
        {
            metadata.AppendLine("""    <meta name="dcterms:conformsTo" content="EPUB Accessibility 1.1 - WCAG 2.1 Level AA"/>""");
            metadata.AppendLine("""    <meta name="schema:accessMode" content="textual"/>""");
            metadata.AppendLine("""    <meta name="schema:accessModeSufficient" content="textual"/>""");
            metadata.AppendLine("""    <meta name="schema:accessibilityFeature" content="tableOfContents"/>""");
            metadata.AppendLine("""    <meta name="schema:accessibilityHazard" content="none"/>""");
            metadata.AppendLine("""    <meta name="schema:accessibilitySummary" content="A short text-only sample with a table of contents."/>""");
        }

        var coverItem = book.HasCover ? """<item id="cover-image" href="images/cover.png" media-type="image/png"/>""" : string.Empty;
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <package xmlns="http://www.idpf.org/2007/opf" version="2.0" unique-identifier="bookid">
              <metadata xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:opf="http://www.idpf.org/2007/opf">
            {metadata}  </metadata>
              <manifest>
                <item id="chapter1" href="chapter1.xhtml" media-type="application/xhtml+xml"/>
                <item id="ncx" href="toc.ncx" media-type="application/x-dtbncx+xml"/>
                {coverItem}
              </manifest>
              <spine toc="ncx">
                <itemref idref="chapter1"/>
              </spine>
            </package>
            """;
    }

    private static string Ncx(int seed) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1">
          <head><meta name="dtb:uid" content="sample-{seed}"/></head>
          <docTitle><text>Sample</text></docTitle>
          <navMap><navPoint id="p1" playOrder="1"><navLabel><text>Chapter 1</text></navLabel><content src="chapter1.xhtml"/></navPoint></navMap>
        </ncx>
        """;

    private static string Chapter(SampleBook book) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <html xmlns="http://www.w3.org/1999/xhtml"><head><title>{X(book.Title)}</title></head><body><p>{X(book.Title)}</p></body></html>
        """;

    private static void Add(ZipArchive zip, string name, byte[] data, CompressionLevel level = CompressionLevel.Optimal)
    {
        var entry = zip.CreateEntry(name, level);
        entry.LastWriteTime = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using var stream = entry.Open();
        stream.Write(data);
    }

    private static string X(string value) => SecurityElement.Escape(value);
}

internal static class SamplePng
{
    private static readonly uint[] Table = BuildTable();

    public static byte[] Solid(int width, int height, byte red, byte green, byte blue)
    {
        var raw = new byte[height * ((width * 3) + 1)];
        for (var y = 0; y < height; y++)
        {
            var offset = y * ((width * 3) + 1);
            for (var x = 0; x < width; x++)
            {
                raw[offset + 1 + (x * 3)] = red;
                raw[offset + 2 + (x * 3)] = green;
                raw[offset + 3 + (x * 3)] = blue;
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = 2;
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", compressed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream output, string type, byte[] data)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buffer, data.Length);
        output.Write(buffer);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        output.Write(typeBytes);
        output.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(buffer, Crc(typeBytes, data));
        output.Write(buffer);
    }

    private static uint Crc(byte[] type, byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in type.Concat(data))
        {
            crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (var n = 0u; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}

internal static class SampleFormats
{
    public static int WriteAll(string directory)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, "sample-document.pdf"), SamplePdf.Build("A Sample Document", "Penny Paper", 3));
        File.WriteAllBytes(Path.Combine(directory, "sample-kindle.azw3"), SampleMobi.Build("A Sample Kindle Book", "Kit Kindle"));
        File.WriteAllBytes(Path.Combine(directory, "sample-mobipocket.mobi"), SampleMobi.Build("A Sample Mobipocket Book", "Mo Pocket"));
        File.WriteAllText(Path.Combine(directory, "sample-fiction.fb2"), Fb2(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(directory, "sample-notes.md"), Markdown(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(directory, "sample-plain.txt"), PlainText(), new UTF8Encoding(false));
        var pages = Enumerable.Range(1, 3).Select(i => ($"page-{i:D2}.png", SamplePng.Solid(400 + i, 600 + i, (byte)(i * 70), 120, 200))).ToList();
        var withInfo = pages.Append(("ComicInfo.xml", Encoding.UTF8.GetBytes(ComicInfo()))).ToList();
        File.WriteAllBytes(Path.Combine(directory, "sample-comic.cbz"), SampleArchives.Zip(withInfo));
        File.WriteAllBytes(Path.Combine(directory, "sample-comic.cbr"), SampleArchives.Rar(pages));
        File.WriteAllBytes(Path.Combine(directory, "sample-comic.cb7"), SampleArchives.SevenZip(pages));
        File.WriteAllBytes(Path.Combine(directory, "sample-comic.cbt"), SampleArchives.Tar(pages));
        var webp = Convert.FromBase64String("UklGRhoAAABXRUJQVlA4TA0AAAAvAAAAEAcQERGIiP4HAA==");
        File.WriteAllBytes(Path.Combine(directory, "sample-webp-comic.cbz"), SampleArchives.Zip([("page-01.webp", webp), ("page-02.webp", webp)]));
        var audiobook = Path.Combine(directory, "sample-audiobook");
        Directory.CreateDirectory(audiobook);
        for (var track = 1; track <= 2; track++)
        {
            File.WriteAllBytes(Path.Combine(audiobook, $"{track:D2}.mp3"), SampleMp3.Build("A Sample Audiobook", "Nell Narrator", $"Part {track}", track));
        }

        var chapters = new (string Title, double Start)[] { ("Opening", 0), ("Middle", 200), ("Close", 400) };
        File.WriteAllBytes(Path.Combine(directory, "sample-chaptered.m4b"), SampleM4b.Build("A Sample Chaptered Audiobook", "Cleo Chapters", 600, chapters));
        return 13;
    }

    private static string Fb2() => """
        <?xml version="1.0" encoding="UTF-8"?>
        <FictionBook xmlns="http://www.gribuser.ru/xml/fictionbook/2.0">
          <description>
            <title-info>
              <genre>sf</genre>
              <author><first-name>Fern</first-name><last-name>Fictionbook</last-name></author>
              <book-title>A Sample FictionBook</book-title>
              <annotation><p>A generated FictionBook sample.</p></annotation>
              <lang>en</lang>
            </title-info>
          </description>
          <body><section><p>Once upon a time.</p></section></body>
        </FictionBook>
        """;

    private static string Markdown() => """
        ---
        title: A Sample Markdown Book
        author: Mark Down
        description: A generated Markdown sample.
        language: en
        tags: [notes]
        ---

        # A Sample Markdown Book

        Some text.
        """;

    private static string PlainText() => """
        Title: A Sample Plain Text Book

        Author: Tex Plain

        Language: English

        Chapter one.
        """;

    private static string ComicInfo() => """
        <?xml version="1.0" encoding="UTF-8"?>
        <ComicInfo>
          <Title>A Sample Comic</Title>
          <Series>Sample Comics</Series>
          <Number>1</Number>
          <Writer>Wren Writer</Writer>
          <Penciller>Pip Penciller</Penciller>
          <Summary>A generated comic sample.</Summary>
          <PageCount>3</PageCount>
        </ComicInfo>
        """;
}

internal static class SamplePdf
{
    public static byte[] Build(string title, string author, int pages)
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(0, pages).Select(i => $"{4 + (i * 2)} 0 R"))}] /Count {pages} >>",
            $"<< /Title ({title}) /Author ({author}) /CreationDate (D:20200102030405Z) >>",
        };
        const string Content = "0.2 0.4 0.8 rg 20 20 150 200 re f";
        for (var i = 0; i < pages; i++)
        {
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 400] /Contents {5 + (i * 2)} 0 R >>");
            objects.Add($"<< /Length {Content.Length} >>\nstream\n{Content}\nendstream");
        }

        using var output = new MemoryStream();
        var offsets = new List<long>();
        Write(output, "%PDF-1.7\n");
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(output.Length);
            Write(output, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = output.Length;
        var table = new StringBuilder($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            table.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        table.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R /Info 3 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        Write(output, table.ToString());
        return output.ToArray();
    }

    private static void Write(MemoryStream output, string text) => output.Write(Encoding.ASCII.GetBytes(text));
}

internal static class SampleMobi
{
    private const int HeaderLength = 232;

    public static byte[] Build(string title, string author)
    {
        var text = Encoding.UTF8.GetBytes("Hello from a sample Kindle book.");
        byte[][] records = [RecordZero(title, author, text.Length), text];
        var headerLength = 78 + (records.Length * 8) + 2;
        var output = new byte[headerLength + records.Sum(r => r.Length)];
        Encoding.ASCII.GetBytes("Sample_Kindle").CopyTo(output, 0);
        Encoding.ASCII.GetBytes("BOOKMOBI").CopyTo(output, 60);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(76), (ushort)records.Length);
        var offset = headerLength;
        for (var i = 0; i < records.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(78 + (i * 8)), (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(78 + (i * 8) + 4), (uint)(i * 2));
            records[i].CopyTo(output, offset);
            offset += records[i].Length;
        }

        return output;
    }

    private static byte[] RecordZero(string title, string author, int textLength)
    {
        var exth = Exth((100, author), (101, "Sample Press"), (103, "A generated Kindle sample."), (524, "en"));
        var name = Encoding.UTF8.GetBytes(title);
        var nameOffset = 16 + HeaderLength + exth.Length;
        var record = new byte[nameOffset + name.Length + 4];
        BinaryPrimitives.WriteUInt16BigEndian(record.AsSpan(0), 1);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(4), (uint)textLength);
        BinaryPrimitives.WriteUInt16BigEndian(record.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt16BigEndian(record.AsSpan(10), 4096);
        Encoding.ASCII.GetBytes("MOBI").CopyTo(record, 16);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(20), HeaderLength);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(24), 2);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x1C), 65001);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x54), (uint)nameOffset);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x58), (uint)name.Length);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x5C), 0x0809);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x6C), uint.MaxValue);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(0x80), 0x40u);
        exth.CopyTo(record, 16 + HeaderLength);
        name.CopyTo(record, nameOffset);
        return record;
    }

    private static byte[] Exth(params (uint Type, string Value)[] entries)
    {
        var items = entries.Select(e => (e.Type, Data: Encoding.UTF8.GetBytes(e.Value))).ToList();
        var length = 12 + items.Sum(i => 8 + i.Data.Length);
        var exth = new byte[(length + 3) & ~3];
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

internal static class SampleMp3
{
    private const int FrameLength = 36;
    private const int Frames = 5_000;

    public static byte[] Build(string album, string artist, string title, int track)
    {
        using var output = new MemoryStream();
        var frames = new MemoryStream();
        TextFrame(frames, "TALB", album);
        TextFrame(frames, "TPE1", artist);
        TextFrame(frames, "TIT2", title);
        TextFrame(frames, "TRCK", track.ToString(CultureInfo.InvariantCulture));
        var size = (int)frames.Length;
        output.Write([0x49, 0x44, 0x33, 3, 0, 0, (byte)((size >> 21) & 0x7F), (byte)((size >> 14) & 0x7F), (byte)((size >> 7) & 0x7F), (byte)(size & 0x7F)]);
        frames.WriteTo(output);
        var frame = new byte[FrameLength];
        frame[0] = 0xFF;
        frame[1] = 0xF3;
        frame[2] = 0x18;
        frame[3] = 0xC0;
        for (var i = 0; i < Frames; i++)
        {
            output.Write(frame);
        }

        return output.ToArray();
    }

    private static void TextFrame(MemoryStream output, string id, string value)
    {
        var data = Encoding.Latin1.GetBytes(value);
        Span<byte> header = stackalloc byte[10];
        Encoding.ASCII.GetBytes(id).CopyTo(header);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], data.Length + 1);
        output.Write(header);
        output.WriteByte(0);
        output.Write(data);
    }
}

internal static class SampleM4b
{
    private const int SampleRate = 44100;
    private const int SampleSize = 16;
    private const int DataLength = 4096;

    public static byte[] Build(string title, string artist, double seconds, IReadOnlyList<(string Title, double Start)> chapters)
    {
        var ftyp = Atom("ftyp", Ascii("M4B "), U32(0), Ascii("M4B "), Ascii("mp42"), Ascii("isom"));
        var data = new byte[DataLength];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)((i * 31) + 7);
        }

        var offset = ftyp.Length + Moov(0, title, artist, seconds, chapters).Length + 8;
        return [.. ftyp, .. Moov((uint)offset, title, artist, seconds, chapters), .. Atom("mdat", data)];
    }

    private static byte[] Moov(uint dataOffset, string title, string artist, double seconds, IReadOnlyList<(string Title, double Start)> chapters)
    {
        var durationMs = (uint)Math.Round(seconds * 1000);
        const uint samples = DataLength / SampleSize;
        var units = (uint)Math.Round(seconds * SampleRate);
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
            Atom("stts", U32(0), U32(1), U32(samples), U32(units / samples)),
            Atom("stsc", U32(0), U32(1), U32(1), U32(samples), U32(1)),
            Atom("stsz", U32(0), U32(SampleSize), U32(samples)),
            Atom("stco", U32(0), U32(1), U32(dataOffset)));
        var trak = Atom("trak", tkhd, Atom("mdia", mdhd, hdlr, Atom("minf", smhd, dinf, stbl)));
        return Atom("moov", mvhd, trak, Atom("udta", Chpl(chapters), Meta(title, artist)));
    }

    private static byte[] Chpl(IReadOnlyList<(string Title, double Start)> chapters)
    {
        var parts = new List<byte[]> { U32(0x01000000), new byte[] { 0 }, U32((uint)chapters.Count) };
        foreach (var (title, start) in chapters)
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

    private static byte[] Meta(string title, string artist)
    {
        var hdlr = Atom("hdlr", U32(0), U32(0), Ascii("mdir"), Ascii("appl"), U32(0), U32(0), [0]);
        return Atom("meta", U32(0), hdlr, Atom("ilst", Item("nam", title), Item("ART", artist), Item("alb", title)));
    }

    private static byte[] Item(string key, string value)
    {
        var data = Atom("data", U32(1), U32(0), Encoding.UTF8.GetBytes(value));
        return [.. U32((uint)(8 + data.Length)), 0xA9, (byte)key[0], (byte)key[1], (byte)key[2], .. data];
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

internal static class SampleArchives
{
    private static readonly DateTimeOffset Stamp = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static byte[] Zip(IEnumerable<(string Name, byte[] Data)> entries)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, data) in entries)
            {
                var entry = zip.CreateEntry(name);
                entry.LastWriteTime = Stamp;
                using var stream = entry.Open();
                stream.Write(data);
            }
        }

        return output.ToArray();
    }

    public static byte[] Tar(IEnumerable<(string Name, byte[] Data)> entries)
    {
        using var output = new MemoryStream();
        using (var writer = new System.Formats.Tar.TarWriter(output, System.Formats.Tar.TarEntryFormat.Ustar, leaveOpen: true))
        {
            foreach (var (name, data) in entries)
            {
                var entry = new System.Formats.Tar.UstarTarEntry(System.Formats.Tar.TarEntryType.RegularFile, name)
                {
                    DataStream = new MemoryStream(data),
                    ModificationTime = Stamp,
                };
                writer.WriteEntry(entry);
            }
        }

        return output.ToArray();
    }

    public static byte[] Rar(IEnumerable<(string Name, byte[] Data)> entries)
    {
        using var output = new MemoryStream();
        output.Write([0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00]);
        output.Write(RarBlock(0x73, 0x0008, new byte[6]));
        var first = true;
        foreach (var (name, data) in entries)
        {
            var nameBytes = Encoding.ASCII.GetBytes(name);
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
            output.Write(RarBlock(0x74, first ? (ushort)0x8000 : (ushort)0x8010, body));
            first = false;
            output.Write(data);
        }

        output.Write(RarBlock(0x7B, 0x4000, []));
        return output.ToArray();
    }

    public static byte[] SevenZip(IReadOnlyList<(string Name, byte[] Data)> entries)
    {
        var total = (ulong)entries.Sum(e => e.Data.Length);
        var header = new MemoryStream();
        header.Write([0x01, 0x04, 0x06]);
        Number(header, 0);
        Number(header, 1);
        header.WriteByte(0x09);
        Number(header, total);
        header.Write([0x00, 0x07, 0x0B]);
        Number(header, 1);
        header.Write([0x00, 0x01, 0x01, 0x00, 0x0C]);
        Number(header, total);
        header.Write([0x00, 0x08, 0x0D]);
        Number(header, (ulong)entries.Count);
        header.WriteByte(0x09);
        foreach (var entry in entries.Take(entries.Count - 1))
        {
            Number(header, (ulong)entry.Data.Length);
        }

        header.Write([0x00, 0x00, 0x05]);
        Number(header, (ulong)entries.Count);
        var names = entries.SelectMany(e => Encoding.Unicode.GetBytes(e.Name + "\0")).ToArray();
        header.WriteByte(0x11);
        Number(header, (ulong)names.Length + 1);
        header.WriteByte(0x00);
        header.Write(names);
        header.Write([0x00, 0x00]);
        var headerBytes = header.ToArray();

        var start = new byte[20];
        BinaryPrimitives.WriteUInt64LittleEndian(start, total);
        BinaryPrimitives.WriteUInt64LittleEndian(start.AsSpan(8), (ulong)headerBytes.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(start.AsSpan(16), Crc32(headerBytes));
        using var output = new MemoryStream();
        output.Write([0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C, 0x00, 0x04]);
        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(crc, Crc32(start));
        output.Write(crc);
        output.Write(start);
        foreach (var (_, data) in entries)
        {
            output.Write(data);
        }

        output.Write(headerBytes);
        return output.ToArray();
    }

    private static void Number(MemoryStream output, ulong value)
    {
        for (var extra = 0; extra < 8; extra++)
        {
            if (value < 1UL << (7 * (extra + 1)))
            {
                output.WriteByte((byte)(((0xFF00 >> extra) & 0xFF) | (int)(value >> (8 * extra))));
                for (var i = 0; i < extra; i++)
                {
                    output.WriteByte((byte)(value >> (8 * i)));
                }

                return;
            }
        }

        output.WriteByte(0xFF);
        for (var i = 0; i < 8; i++)
        {
            output.WriteByte((byte)(value >> (8 * i)));
        }
    }

    private static byte[] RarBlock(byte type, ushort flags, byte[] body)
    {
        var block = new byte[7 + body.Length];
        block[2] = type;
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(3), flags);
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(5), (ushort)block.Length);
        body.CopyTo(block, 7);
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(0), (ushort)(Crc32(block.AsSpan(2)) & 0xFFFF));
        return block;
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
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

internal static class SampleBulk
{
    private const int PerFolder = 1000;
    private const int ComicEvery = 50;

    private static readonly string[] FirstNames = ["Alba", "Bastian", "Cecily", "Dario", "Elin", "Faro", "Greta", "Hamish", "Ines", "Jory", "Kasia", "Lorcan", "Mira", "Niall", "Odile", "Pavel", "Quinn", "Rosa", "Silas", "Tamsin", "Ulla", "Viggo", "Wren", "Yusuf", "Zelda"];
    private static readonly string[] LastNames = ["Abernethy", "Blackwood", "Carrow", "Delacroix", "Ellery", "Fairbairn", "Gallagher", "Holloway", "Ingram", "Jessop", "Kowalczyk", "Lindgren", "Mercer", "Nakamura", "Oyelaran", "Pembroke", "Quayle", "Rourke", "Sandoval", "Thackeray", "Underwood", "Vasquez", "Whitlock", "Yardley", "Zimmerman", "Achterberg", "Bellweather", "Castellanos", "Drummond", "Esterhazy", "Fitzgerald", "Grimaldi", "Hargreaves", "Iwasaki", "Jablonski", "Kirkpatrick", "Lockhart", "Montague", "Northcott", "Ollerenshaw"];
    private static readonly string[] Adjectives = ["Silent", "Crimson", "Hidden", "Northern", "Distant", "Golden", "Broken", "Hollow", "Wandering", "Forgotten", "Secret", "Burning", "Frozen", "Gentle", "Restless", "Ancient"];
    private static readonly string[] Nouns = ["Harbour", "Lantern", "Orchard", "Compass", "Meadow", "Tower", "River", "Garden", "Archive", "Voyage", "Signal", "Kingdom", "Mirror", "Engine", "Island", "Library", "Observatory", "Forest", "Market", "Bridge"];
    private static readonly string[] Tags = ["Adventure", "Mystery", "Science Fiction", "History", "Poetry", "Romance", "Fantasy", "Biography", "Travel", "Philosophy", "Cookery", "Horror"];
    private static readonly string[] Languages = ["en", "en", "en", "en", "fr", "de", "es", "it"];

    public static (int Books, int Comics) Write(string root, int count)
    {
        var bulkRoot = Path.Combine(root, "bulk");
        var comicsRoot = Path.Combine(root, "comics");
        var covers = Enumerable.Range(0, 24).Select(i => SamplePng.Solid(300, 450, (byte)(i * 37), (byte)(i * 59), (byte)(i * 83))).ToArray();
        var pages = Enumerable.Range(1, 8).Select(i => ($"page-{i:D2}.png", SamplePng.Solid(800, 1200, (byte)(i * 30), 90, 160))).ToArray();
        var comics = 0;
        var books = 0;
        Parallel.For(1, count + 1, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
        {
            var folder = $"{(i - 1) / PerFolder:D3}";
            if (i % ComicEvery == 0)
            {
                var directory = Path.Combine(comicsRoot, folder);
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory, $"comic-{i:D6}.cbz"), SampleArchives.Zip(pages));
                Interlocked.Increment(ref comics);
                return;
            }

            var target = Path.Combine(bulkRoot, folder);
            Directory.CreateDirectory(target);
            File.WriteAllBytes(Path.Combine(target, $"book-{i:D6}.epub"), SampleEpub.Build(Book(i), 1000 + i, covers[i % covers.Length]));
            Interlocked.Increment(ref books);
        });
        return (books, comics);
    }

    private static SampleBook Book(int i)
    {
        var author = $"{FirstNames[i % FirstNames.Length]} {LastNames[(i / FirstNames.Length) % LastNames.Length]}";
        var title = $"The {Adjectives[i % Adjectives.Length]} {Nouns[(i / Adjectives.Length) % Nouns.Length]} {i}";
        (string, int)? series = i % 3 == 0 ? ($"{Nouns[i % Nouns.Length]} Chronicles {i % 400}", (i / 400 % 20) + 1) : null;
        return new SampleBook(title, author, Languages[i % Languages.Length], [Tags[i % Tags.Length], Tags[(i / 7) % Tags.Length]], series, i % 10 != 0);
    }
}
