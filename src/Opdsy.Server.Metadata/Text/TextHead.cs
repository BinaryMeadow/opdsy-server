using System.Text;

namespace Opdsy.Server.Metadata.Text;

internal static class TextHead
{
    public const int MaxCharacters = 64 * 1024;

    public static string Read(string path)
    {
        using var stream = BookFiles.OpenSync(path);
        using var reader = new StreamReader(stream, new UTF8Encoding(false, false), detectEncodingFromByteOrderMarks: true);
        var buffer = new char[MaxCharacters];
        var total = 0;
        int read;
        while (total < buffer.Length && (read = reader.Read(buffer, total, buffer.Length - total)) > 0)
        {
            total += read;
        }

        var text = new string(buffer, 0, total);
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            throw new InvalidBookException("The text file contains binary data.");
        }

        return text.Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
