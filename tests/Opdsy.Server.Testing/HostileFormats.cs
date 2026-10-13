using System.IO.Compression;
using System.Text;

namespace Opdsy.Server.Testing;

public static class HostileFormats
{
    public const string XssDescription =
        "<p onclick=\"alert(1)\">Safe text<script>alert('xss')</script><img src=x onerror=alert(2)><a href=\"javascript:alert(3)\">link</a><iframe src=\"https://evil.example\"></iframe></p>";

    public static byte[] ZipBomb(int megabytes = 20)
    {
        var zeros = new byte[megabytes * 1024 * 1024];
        return ComicBuilder.Zip([("page001.png", TestImages.Png(10, 10)), ("bomb.png", zeros)], CompressionLevel.SmallestSize);
    }

    public static byte[] ManyEntries(int count)
    {
        var page = TestImages.Png(4, 4);
        return ComicBuilder.Zip(Enumerable.Range(0, count).Select(i => ($"p{i:D5}.png", page)));
    }

    public static byte[] TraversalComic() =>
        ComicBuilder.Zip(
        [
            ("../../../../etc/evil.png", TestImages.Png(20, 20)),
            ("/absolute/evil.png", TestImages.Png(21, 21)),
            ("..\\..\\windows\\evil.png", TestImages.Png(22, 22)),
            ("ComicInfo.xml", Encoding.UTF8.GetBytes("<ComicInfo><Title>Traversal</Title></ComicInfo>")),
        ]);

    public static byte[] ComicInfoWithEntity(string secretFilePath) =>
        ComicBuilder.Zip(
        [
            ("001.png", TestImages.Png(20, 20)),
            ("ComicInfo.xml", Encoding.UTF8.GetBytes($"<?xml version=\"1.0\"?><!DOCTYPE c [<!ENTITY x SYSTEM \"file://{secretFilePath}\">]><ComicInfo><Title>&x;</Title></ComicInfo>")),
        ]);

    public static string Fb2WithEntity(string secretFilePath) =>
        $"<?xml version=\"1.0\"?><!DOCTYPE FictionBook [<!ENTITY x SYSTEM \"file://{secretFilePath}\">]><FictionBook><description><title-info><book-title>&x;</book-title></title-info></description></FictionBook>";

    public static byte[] Garbage(int length = 2048)
    {
        var data = new byte[length];
        var state = 42u;
        for (var i = 0; i < data.Length; i++)
        {
            state = (state * 1_103_515_245u) + 12_345u;
            data[i] = (byte)(state >> 16);
        }

        return data;
    }

    public static byte[] Truncate(byte[] data, double fraction = 0.5)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data[..Math.Max(1, (int)(data.Length * fraction))];
    }

    public static string WriteTo(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, data);
        return path;
    }
}
