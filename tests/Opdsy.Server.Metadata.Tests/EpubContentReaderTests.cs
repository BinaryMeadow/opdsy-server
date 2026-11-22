using System.IO.Compression;
using System.Text;
using Opdsy.Server.Metadata.Epub;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

public sealed class EpubContentReaderTests : IDisposable
{
    private readonly TestDirectory directory = new("opdsy-epub-content-");
    private readonly EpubContentReader reader = new();

    [Fact]
    public void Resources_use_the_remembered_package_until_the_file_changes()
    {
        var path = directory.Combine("book.epub");
        Write(path, "text/css");
        var written = File.GetLastWriteTimeUtc(path);
        var length = new FileInfo(path).Length;

        var first = reader.ReadResource(path, "OEBPS/extra.bin");
        File.Delete(path);
        Write(path, "text/xyz");
        File.SetLastWriteTimeUtc(path, written);
        Assert.Equal(length, new FileInfo(path).Length);
        var remembered = reader.ReadResource(path, "OEBPS/extra.bin");
        File.SetLastWriteTimeUtc(path, written.AddMinutes(1));
        var changed = reader.ReadResource(path, "OEBPS/extra.bin");

        Assert.Equal("text/css", first!.MediaType);
        Assert.Equal("body {}"u8.ToArray(), first.Content);
        Assert.Equal("text/css", remembered!.MediaType);
        Assert.Null(changed);
        Assert.Null(reader.ReadResource(path, "OEBPS/missing.css"));
    }

    private static void Write(string path, string mediaType)
    {
        var builder = EpubBuilder.Epub3();
        var opf = builder.Opf().Replace("</manifest>", $"""<item id="extra" href="extra.bin" media-type="{mediaType}"/></manifest>""", StringComparison.Ordinal);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        Add(zip, "mimetype", "application/epub+zip");
        Add(zip, "META-INF/container.xml", EpubBuilder.ContainerXml);
        Add(zip, "OEBPS/content.opf", opf);
        Add(zip, "OEBPS/extra.bin", "body {}");
    }

    private static void Add(ZipArchive zip, string name, string content)
    {
        using var stream = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
        stream.Write(Encoding.UTF8.GetBytes(content));
    }

    public void Dispose() => directory.Dispose();
}
