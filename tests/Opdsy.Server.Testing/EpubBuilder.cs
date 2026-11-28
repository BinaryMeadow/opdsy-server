using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace Opdsy.Server.Testing;

public sealed record EpubAuthor(string Name, string? FileAs = null, string Role = "aut");

public sealed class EpubBuilder
{
    public int Version { get; set; } = 3;
    public string? Title { get; set; } = "A Test Book";
    public string? Subtitle { get; set; }
    public string? TitleSort { get; set; }
    public List<EpubAuthor> Authors { get; } = [new("Jane Writer", "Writer, Jane")];
    public List<EpubAuthor> Contributors { get; } = [];
    public string? Language { get; set; } = "en";
    public string? Publisher { get; set; }
    public string? Description { get; set; }
    public string? Date { get; set; }
    public string Identifier { get; set; } = $"urn:uuid:{Guid.NewGuid()}";
    public string? Isbn { get; set; }
    public List<string> Subjects { get; } = [];
    public (string Name, string Index)? CalibreSeries { get; set; }
    public (string Name, string Position)? Collection { get; set; }
    public byte[]? Cover { get; set; }
    public string CoverMediaType { get; set; } = "image/png";
    public string Body { get; set; } = "Hello.";
    public string? RawOpf { get; set; }
    public string? RawContainer { get; set; }
    public string? RawNcx { get; set; }
    public string? RawNav { get; set; }
    public List<(string Name, byte[] Data)> ExtraEntries { get; } = [];
    public List<string> ExtraMetadata { get; } = [];
    public string? PageProgression { get; set; }

    public static EpubBuilder Epub2() => new() { Version = 2 };

    public static EpubBuilder Epub3() => new() { Version = 3 };

    public static EpubBuilder WithoutMetadata()
    {
        var builder = new EpubBuilder { Title = null, Language = null };
        builder.Authors.Clear();
        return builder;
    }

    public EpubBuilder WithCover(int width, int height)
    {
        Cover = TestImages.Png(width, height);
        CoverMediaType = "image/png";
        return this;
    }

    public string WriteTo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, Build());
        return path;
    }

    public byte[] Build()
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "mimetype", "application/epub+zip", CompressionLevel.NoCompression);
            Add(zip, "META-INF/container.xml", RawContainer ?? ContainerXml);
            Add(zip, "OEBPS/content.opf", RawOpf ?? Opf());
            Add(zip, "OEBPS/chapter1.xhtml", Chapter());
            Add(zip, Version == 3 ? "OEBPS/nav.xhtml" : "OEBPS/toc.ncx", Version == 3 ? RawNav ?? Nav : RawNcx ?? Ncx());
            if (Cover is not null)
            {
                Add(zip, "OEBPS/images/cover" + Extension(CoverMediaType), Cover);
            }

            foreach (var (name, data) in ExtraEntries)
            {
                Add(zip, name, data);
            }
        }

        return output.ToArray();
    }

    public const string ContainerXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
          <rootfiles>
            <rootfile full-path="OEBPS/content.opf" media-type="application/oebps-package+xml"/>
          </rootfiles>
        </container>
        """;

    private const string Nav = """
        <?xml version="1.0" encoding="UTF-8"?>
        <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops">
          <head><title>Contents</title></head>
          <body><nav epub:type="toc"><ol><li><a href="chapter1.xhtml">Chapter 1</a></li></ol></nav></body>
        </html>
        """;

    public string Opf()
    {
        var metadata = new StringBuilder();
        AppendTitle(metadata);
        AppendCreators(metadata, Authors, "dc:creator", "creator");
        AppendCreators(metadata, Contributors, "dc:contributor", "contributor");
        metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <dc:identifier id="bookid">{X(Identifier)}</dc:identifier>""");
        if (Isbn is not null)
        {
            metadata.AppendLine(Version == 3
                ? $"""    <dc:identifier id="isbn">urn:isbn:{X(Isbn)}</dc:identifier>"""
                : $"""    <dc:identifier opf:scheme="ISBN">{X(Isbn)}</dc:identifier>""");
        }

        Element(metadata, "dc:language", Language);
        Element(metadata, "dc:publisher", Publisher);
        Element(metadata, "dc:description", Description);
        Element(metadata, "dc:date", Date);
        foreach (var subject in Subjects)
        {
            Element(metadata, "dc:subject", subject);
        }

        AppendSeries(metadata);
        foreach (var extra in ExtraMetadata)
        {
            metadata.AppendLine(CultureInfo.InvariantCulture, $"    {extra}");
        }

        if (Version == 3)
        {
            metadata.AppendLine("""    <meta property="dcterms:modified">2024-01-01T00:00:00Z</meta>""");
        }

        if (Cover is not null && Version == 2)
        {
            metadata.AppendLine("""    <meta name="cover" content="cover-image"/>""");
        }

        var coverItem = Cover is null
            ? ""
            : $"""    <item id="cover-image" href="images/cover{Extension(CoverMediaType)}" media-type="{CoverMediaType}"{(Version == 3 ? " properties=\"cover-image\"" : "")}/>""";
        var navItem = Version == 3
            ? """    <item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav"/>"""
            : """    <item id="ncx" href="toc.ncx" media-type="application/x-dtbncx+xml"/>""";
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <package xmlns="http://www.idpf.org/2007/opf" version="{(Version == 3 ? "3.0" : "2.0")}" unique-identifier="bookid">
              <metadata xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:opf="http://www.idpf.org/2007/opf">
            {metadata}  </metadata>
              <manifest>
                <item id="chapter1" href="chapter1.xhtml" media-type="application/xhtml+xml"/>
            {navItem}
            {coverItem}
              </manifest>
              <spine{(Version == 2 ? " toc=\"ncx\"" : "")}{(PageProgression is null ? "" : $" page-progression-direction=\"{PageProgression}\"")}>
                <itemref idref="chapter1"/>
              </spine>
            </package>
            """;
    }

    private void AppendTitle(StringBuilder metadata)
    {
        if (Title is null)
        {
            return;
        }

        if (Version == 3)
        {
            metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <dc:title id="main-title">{X(Title)}</dc:title>""");
            metadata.AppendLine("""    <meta refines="#main-title" property="title-type">main</meta>""");
            if (TitleSort is not null)
            {
                metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <meta refines="#main-title" property="file-as">{X(TitleSort)}</meta>""");
            }

            if (Subtitle is not null)
            {
                metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <dc:title id="sub-title">{X(Subtitle)}</dc:title>""");
                metadata.AppendLine("""    <meta refines="#sub-title" property="title-type">subtitle</meta>""");
            }

            return;
        }

        metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <dc:title>{X(Title)}</dc:title>""");
        if (TitleSort is not null)
        {
            metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <meta name="calibre:title_sort" content="{X(TitleSort)}"/>""");
        }
    }

    private void AppendCreators(StringBuilder metadata, List<EpubAuthor> people, string element, string prefix)
    {
        for (var i = 0; i < people.Count; i++)
        {
            var person = people[i];
            if (Version == 3)
            {
                var id = $"{prefix}{i}";
                metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <{element} id="{id}">{X(person.Name)}</{element}>""");
                metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <meta refines="#{id}" property="role" scheme="marc:relators">{X(person.Role)}</meta>""");
                if (person.FileAs is not null)
                {
                    metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <meta refines="#{id}" property="file-as">{X(person.FileAs)}</meta>""");
                }

                continue;
            }

            var fileAs = person.FileAs is null ? "" : $" opf:file-as=\"{X(person.FileAs)}\"";
            metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <{element} opf:role="{X(person.Role)}"{fileAs}>{X(person.Name)}</{element}>""");
        }
    }

    private void AppendSeries(StringBuilder metadata)
    {
        if (CalibreSeries is { } calibre)
        {
            metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <meta name="calibre:series" content="{X(calibre.Name)}"/>""");
            metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <meta name="calibre:series_index" content="{X(calibre.Index)}"/>""");
        }

        if (Collection is { } collection)
        {
            metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <meta property="belongs-to-collection" id="collection">{X(collection.Name)}</meta>""");
            metadata.AppendLine("""    <meta refines="#collection" property="collection-type">series</meta>""");
            metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <meta refines="#collection" property="group-position">{X(collection.Position)}</meta>""");
        }
    }

    private string Chapter() => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <html xmlns="http://www.w3.org/1999/xhtml"><head><title>Chapter 1</title></head><body><p>{X(Body)}</p></body></html>
        """;

    private string Ncx() => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1">
          <head><meta name="dtb:uid" content="{X(Identifier)}"/></head>
          <docTitle><text>{X(Title ?? "")}</text></docTitle>
          <navMap><navPoint id="n1" playOrder="1"><navLabel><text>Chapter 1</text></navLabel><content src="chapter1.xhtml"/></navPoint></navMap>
        </ncx>
        """;

    private static void Element(StringBuilder metadata, string name, string? value)
    {
        if (value is not null)
        {
            metadata.AppendLine(CultureInfo.InvariantCulture, $"""    <{name}>{X(value)}</{name}>""");
        }
    }

    private static string Extension(string mediaType) => mediaType switch
    {
        "image/jpeg" => ".jpg",
        "image/gif" => ".gif",
        _ => ".png",
    };

    private static string X(string value) => SecurityElement.Escape(value);

    private static void Add(ZipArchive zip, string name, string content, CompressionLevel level = CompressionLevel.Optimal) =>
        Add(zip, name, Encoding.UTF8.GetBytes(content), level);

    private static void Add(ZipArchive zip, string name, byte[] content, CompressionLevel level = CompressionLevel.Optimal)
    {
        var entry = zip.CreateEntry(name, level);
        using var stream = entry.Open();
        stream.Write(content);
    }
}
