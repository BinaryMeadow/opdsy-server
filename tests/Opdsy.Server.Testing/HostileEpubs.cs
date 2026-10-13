using System.IO.Compression;
using System.Text;

namespace Opdsy.Server.Testing;

public static class HostileEpubs
{
    public static byte[] ExternalEntityInOpf(string secretFilePath)
    {
        var builder = new EpubBuilder { Title = "&xxe;" };
        var opf = builder.Opf().Replace("&amp;xxe;", "&xxe;", StringComparison.Ordinal);
        builder.RawOpf = opf.Replace(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>",
            $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE package [ <!ENTITY xxe SYSTEM \"file://{secretFilePath}\"> ]>",
            StringComparison.Ordinal);
        return builder.Build();
    }

    public static byte[] ExternalEntityInContainer(string secretFilePath)
    {
        var builder = new EpubBuilder
        {
            RawContainer = $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE container [ <!ENTITY xxe SYSTEM "file://{secretFilePath}"> ]>
                <container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
                  <rootfiles><rootfile full-path="OEBPS/content.opf" media-type="application/oebps-package+xml"/></rootfiles>
                  <x>&xxe;</x>
                </container>
                """,
        };
        return builder.Build();
    }

    public static byte[] EntityExpansion()
    {
        var builder = new EpubBuilder { Title = "&lol4;" };
        var opf = builder.Opf().Replace("&amp;lol4;", "&lol4;", StringComparison.Ordinal);
        builder.RawOpf = opf.Replace(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>",
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE package [
              <!ENTITY lol "lol">
              <!ENTITY lol2 "&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;">
              <!ENTITY lol3 "&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;">
              <!ENTITY lol4 "&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;">
            ]>
            """,
            StringComparison.Ordinal);
        return builder.Build();
    }

    public static byte[] MalformedZip() => Encoding.ASCII.GetBytes("PK\u0003\u0004 this is not really a zip archive at all");

    public static byte[] TruncatedZip()
    {
        var valid = new EpubBuilder().Build();
        return valid[..(valid.Length / 2)];
    }

    public static byte[] TraversalEntry(string entryName = "../../evil.txt")
    {
        var builder = new EpubBuilder();
        builder.ExtraEntries.Add((entryName, Encoding.UTF8.GetBytes("pwned")));
        return builder.Build();
    }

    public static byte[] MissingContainer()
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var stream = zip.CreateEntry("mimetype").Open();
            stream.Write(Encoding.ASCII.GetBytes("application/epub+zip"));
        }

        return output.ToArray();
    }
}
