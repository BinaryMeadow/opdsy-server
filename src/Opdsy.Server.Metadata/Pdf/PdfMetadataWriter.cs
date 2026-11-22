using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.CrossReference;
using UglyToad.PdfPig.Tokens;
using UglyToad.PdfPig.Writer;

namespace Opdsy.Server.Metadata.Pdf;

public static partial class PdfMetadataWriter
{
    public static bool Supports(string path) => string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);

    public static Task<IReadOnlyList<string>> WriteAsync(string path, BookMetadataUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(update);
        return MetadataFileWriter.ReplaceAsync(
            path,
            async temp =>
            {
                var plan = await Task.Run(() => Plan(path, update, DateTimeOffset.UtcNow), cancellationToken);
                await MetadataFileWriter.CopyAsync(path, temp, cancellationToken);
                await using var output = new FileStream(temp, FileMode.Append, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                await output.WriteAsync(plan.Bytes, cancellationToken);
                return plan.Written;
            },
            cancellationToken);
    }

    internal sealed record Update(byte[] Bytes, IReadOnlyList<string> Written);

    private sealed record PdfObject(long Number, int Generation, byte[] Body);

    internal static Update Plan(string path, BookMetadataUpdate update, DateTimeOffset now)
    {
        var length = new FileInfo(path).Length;
        var previous = StartXref(path);
        try
        {
            using var stream = BookFiles.OpenSync(path);
            using var document = PdfDocument.Open(stream, new ParsingOptions { UseLenientParsing = false, SkipMissingFonts = true });
            var structure = document.Structure;
            var trailer = structure.Trailer;
            if (trailer.EncryptionToken is not null)
            {
                throw new InvalidBookException("Encrypted PDF files cannot be updated.");
            }

            var size = Math.Max(trailer.Size, structure.CrossReferenceTable.ObjectOffsets.Keys.Select(k => k.ObjectNumber + 1).DefaultIfEmpty(0).Max());
            var written = new List<string>();
            var objects = new List<PdfObject>();
            var info = trailer.Info is IndirectReferenceToken { Data: var existing } ? existing : new IndirectReference(size++, 0);
            objects.Add(new PdfObject(info.ObjectNumber, info.Generation, InfoDictionary(document.Information.DocumentInformationDictionary, update, now, written)));
            if (structure.Catalog.CatalogDictionary.TryGet(NameToken.Metadata, out var token)
                && token is IndirectReferenceToken metadata
                && document.TryGetXmpMetadata(out var xmp)
                && PdfXmpWriter.Rewrite(xmp.GetXmlBytes(), update, written) is { } xml)
            {
                objects.Add(new PdfObject(metadata.Data.ObjectNumber, metadata.Data.Generation, XmpStream(xml)));
            }

            if (written.Count == 0)
            {
                throw new InvalidBookException("There is nothing in this suggestion that can be written into a PDF file.");
            }

            var ids = Identifier(trailer);
            var bytes = previous.Table
                ? Append(objects, length, (offsets, start) => XrefTable(offsets, start, size, trailer.Root, info, previous.Offset, ids))
                : Append(objects, length, (offsets, start) => XrefStream(offsets, start, size, trailer.Root, info, previous.Offset, ids));
            return new Update(bytes, written);
        }
        catch (Exception ex) when (ex is not InvalidBookException && ArchiveFailures.IsReadFailure(ex))
        {
            throw new InvalidBookException("The PDF could not be read safely, so it was not changed.", ex);
        }
    }

    private readonly record struct Previous(long Offset, bool Table);

    private static Previous StartXref(string path)
    {
        using var stream = BookFiles.OpenSync(path);
        var tail = (int)Math.Min(stream.Length, 2048);
        stream.Seek(-tail, SeekOrigin.End);
        var buffer = new byte[tail];
        stream.ReadExactly(buffer);
        var text = Encoding.Latin1.GetString(buffer);
        var at = text.LastIndexOf("startxref", StringComparison.Ordinal);
        var digits = at < 0 ? string.Empty : new string([.. text[(at + 9)..].SkipWhile(char.IsWhiteSpace).TakeWhile(char.IsAsciiDigit)]);
        if (!long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var offset) || offset >= stream.Length)
        {
            throw new InvalidBookException("The PDF has no readable cross-reference offset, so it was not changed.");
        }

        stream.Seek(offset, SeekOrigin.Begin);
        var head = new byte[Math.Min(32, stream.Length - offset)];
        stream.ReadExactly(head);
        var start = Encoding.Latin1.GetString(head);
        if (start.StartsWith("xref", StringComparison.Ordinal))
        {
            return new Previous(offset, true);
        }

        return XrefObject().IsMatch(start)
            ? new Previous(offset, false)
            : throw new InvalidBookException("The PDF's cross-reference offset is wrong, so it was not changed.");
    }

    private static byte[] InfoDictionary(DictionaryToken? original, BookMetadataUpdate update, DateTimeOffset now, List<string> written)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { ["ModDate"] = PdfDate(now) };
        void Set(string key, string? value, string field)
        {
            if (value is not null)
            {
                values[key] = TextString(value);
                written.Add(field);
            }
        }

        Set("Title", update.Title, "title");
        Set("Author", update.Authors is { Count: > 0 } authors ? string.Join("; ", authors) : null, "authors");
        Set("Subject", MetadataFileWriter.PlainText(update.Description), "description");
        Set("Keywords", update.Tags is { Count: > 0 } tags ? string.Join(", ", tags) : null, "tags");

        using var body = new MemoryStream();
        Write(body, "<<");
        foreach (var (key, token) in original?.Data ?? new Dictionary<string, IToken>())
        {
            if (values.ContainsKey(key))
            {
                continue;
            }

            Write(body, $"/{key} ");
            TokenWriter.Instance.WriteToken(token, body);
            Write(body, "\n");
        }

        foreach (var (key, value) in values)
        {
            Write(body, $"/{key} {value}\n");
        }

        Write(body, ">>");
        return body.ToArray();
    }

    private static byte[] XmpStream(byte[] xml)
    {
        using var body = new MemoryStream();
        Write(body, $"<< /Type /Metadata /Subtype /XML /Length {xml.Length.ToString(CultureInfo.InvariantCulture)} >>\nstream\n");
        body.Write(xml);
        Write(body, "\nendstream");
        return body.ToArray();
    }

    private static byte[] Append(List<PdfObject> objects, long start, Func<IReadOnlyDictionary<long, (long Offset, int Generation)>, long, byte[]> xref)
    {
        using var output = new MemoryStream();
        Write(output, "\n");
        var offsets = new Dictionary<long, (long Offset, int Generation)>();
        foreach (var item in objects)
        {
            offsets[item.Number] = (start + output.Position, item.Generation);
            Write(output, $"{item.Number.ToString(CultureInfo.InvariantCulture)} {item.Generation.ToString(CultureInfo.InvariantCulture)} obj\n");
            output.Write(item.Body);
            Write(output, "\nendobj\n");
        }

        output.Write(xref(offsets, start + output.Position));
        return output.ToArray();
    }

    private static byte[] XrefTable(IReadOnlyDictionary<long, (long Offset, int Generation)> offsets, long start, long size, IndirectReference root, IndirectReference info, long previous, string ids)
    {
        var text = new StringBuilder("xref\n");
        foreach (var (number, (offset, generation)) in offsets.OrderBy(o => o.Key))
        {
            text.Append(CultureInfo.InvariantCulture, $"{number} 1\n{offset:D10} {generation:D5} n\r\n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {size} /Root {Reference(root)} /Info {Reference(info)} /Prev {previous}{ids} >>\n");
        text.Append(CultureInfo.InvariantCulture, $"startxref\n{start}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    private static byte[] XrefStream(IReadOnlyDictionary<long, (long Offset, int Generation)> offsets, long start, long size, IndirectReference root, IndirectReference info, long previous, string ids)
    {
        var self = size;
        var entries = offsets.Append(new(self, (start, 0))).OrderBy(o => o.Key).ToList();
        var data = new byte[entries.Count * 11];
        for (var i = 0; i < entries.Count; i++)
        {
            var (offset, generation) = entries[i].Value;
            data[i * 11] = 1;
            for (var b = 0; b < 8; b++)
            {
                data[(i * 11) + 1 + b] = (byte)(offset >> (8 * (7 - b)));
            }

            data[(i * 11) + 9] = (byte)(generation >> 8);
            data[(i * 11) + 10] = (byte)generation;
        }

        var index = string.Join(' ', entries.Select(e => $"{e.Key.ToString(CultureInfo.InvariantCulture)} 1"));
        using var output = new MemoryStream();
        Write(output, string.Create(CultureInfo.InvariantCulture, $"{self} 0 obj\n<< /Type /XRef /Size {self + 1} /Root {Reference(root)} /Info {Reference(info)} /Prev {previous}{ids} /W [1 8 2] /Index [{index}] /Length {data.Length} >>\nstream\n"));
        output.Write(data);
        Write(output, string.Create(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{start}\n%%EOF\n"));
        return output.ToArray();
    }

    private static string Identifier(TrailerDictionary trailer)
    {
        if (trailer.Identifier is not { Count: > 0 } identifier)
        {
            return string.Empty;
        }

        var first = identifier[0] switch
        {
            HexToken hex => hex.Bytes.ToArray(),
            StringToken text => text.GetBytes(),
            _ => null,
        };
        return first is null ? string.Empty : $" /ID [<{Convert.ToHexString(first)}> <{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}>]";
    }

    private static string Reference(IndirectReference reference) =>
        string.Create(CultureInfo.InvariantCulture, $"{reference.ObjectNumber} {reference.Generation} R");

    private static string PdfDate(DateTimeOffset value) =>
        value.UtcDateTime.ToString("'(D:'yyyyMMddHHmmss'Z)'", CultureInfo.InvariantCulture);

    private static string TextString(string value)
    {
        if (value.All(c => c is >= ' ' and <= '~' or '\n'))
        {
            var escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal)
                .Replace(")", "\\)", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
            return $"({escaped})";
        }

        return $"<FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(value))}>";
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^\d+\s+\d+\s+obj\b")]
    private static partial System.Text.RegularExpressions.Regex XrefObject();

    private static void Write(Stream stream, string text) => stream.Write(Encoding.Latin1.GetBytes(text));
}
