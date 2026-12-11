using System.Globalization;
using System.Text;

namespace Opdsy.Server.Testing;

public sealed class PdfBuilder
{
    public string? Title { get; set; } = "A Test Document";
    public string? Author { get; set; } = "Pat Author";
    public string? Subject { get; set; }
    public string? Keywords { get; set; }
    public string? CreationDate { get; set; } = "D:20200102030405Z";
    public string? Xmp { get; set; }
    public int Pages { get; set; } = 3;
    public int Width { get; set; } = 300;
    public int Height { get; set; } = 400;

    public string WriteTo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, Build());
        return path;
    }

    public byte[] Build()
    {
        var objects = new List<string>();
        var pageIds = Enumerable.Range(0, Pages).Select(i => 4 + (i * 2)).ToList();
        var metadataId = 4 + (Pages * 2);
        objects.Add(Xmp is null
            ? "<< /Type /Catalog /Pages 2 0 R >>"
            : $"<< /Type /Catalog /Pages 2 0 R /Metadata {metadataId} 0 R >>");
        objects.Add($"<< /Type /Pages /Kids [{string.Join(' ', pageIds.Select(id => $"{id} 0 R"))}] /Count {Pages} >>");
        objects.Add(Info());
        for (var i = 0; i < Pages; i++)
        {
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Width} {Height}] /Contents {pageIds[i] + 1} 0 R >>");
            objects.Add(Stream(string.Create(CultureInfo.InvariantCulture, $"0.2 0.4 0.8 rg 20 20 {Width / 2} {Height / 2} re f")));
        }

        if (Xmp is not null)
        {
            objects.Add(Stream(Xmp, "/Type /Metadata /Subtype /XML"));
        }

        return Assemble(objects);
    }

    public static string XmpPacket(string title, string creator, string description) => $"""
        <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
        <x:xmpmeta xmlns:x="adobe:ns:meta/">
          <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/">
              <dc:title><rdf:Alt><rdf:li xml:lang="x-default">{title}</rdf:li></rdf:Alt></dc:title>
              <dc:creator><rdf:Seq><rdf:li>{creator}</rdf:li></rdf:Seq></dc:creator>
              <dc:description><rdf:Alt><rdf:li xml:lang="x-default">{description}</rdf:li></rdf:Alt></dc:description>
              <dc:language><rdf:Bag><rdf:li>fr</rdf:li></rdf:Bag></dc:language>
            </rdf:Description>
          </rdf:RDF>
        </x:xmpmeta>
        <?xpacket end="w"?>
        """;

    private string Info()
    {
        var info = new StringBuilder("<<");
        Entry(info, "Title", Title);
        Entry(info, "Author", Author);
        Entry(info, "Subject", Subject);
        Entry(info, "Keywords", Keywords);
        Entry(info, "CreationDate", CreationDate);
        return info.Append(" >>").ToString();
    }

    private static void Entry(StringBuilder info, string key, string? value)
    {
        if (value is not null)
        {
            info.Append(CultureInfo.InvariantCulture, $" /{key} ({value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal)})");
        }
    }

    private static string Stream(string content, string extra = "") =>
        $"<< {extra} /Length {Encoding.UTF8.GetByteCount(content)} >>\nstream\n{content}\nendstream";

    private static byte[] Assemble(List<string> objects)
    {
        using var output = new MemoryStream();
        var offsets = new List<long>();
        Write(output, "%PDF-1.7\n%\u00e2\u00e3\u00cf\u00d3\n");
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(output.Length);
            Write(output, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = output.Length;
        var table = new StringBuilder();
        table.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            table.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        table.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R /Info 3 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        Write(output, table.ToString());
        return output.ToArray();
    }

    private static void Write(MemoryStream output, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        output.Write(bytes);
    }
}
