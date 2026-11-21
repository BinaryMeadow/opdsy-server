namespace Opdsy.Server.Admin.Uploads;

internal static class ContentSniffer
{
    public const int HeaderLength = 1024;

    private static readonly byte[] Zip = "PK\u0003\u0004"u8.ToArray();
    private static readonly byte[] Rar = [0x52, 0x61, 0x72, 0x21, 0x1A, 0x07];
    private static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];
    private static readonly byte[] SevenZip = [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C];

    public static bool Matches(string extension, ReadOnlySpan<byte> header)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return extension.ToLowerInvariant() switch
        {
            ".epub" or ".cbz" => header.StartsWith(Zip),
            ".cbr" => header.StartsWith(Rar),
            ".cb7" => header.StartsWith(SevenZip),
            ".cbt" => At(header, 257, "ustar"u8),
            ".pdf" => header.IndexOf("%PDF-"u8) >= 0,
            ".mobi" or ".azw" or ".azw3" => At(header, 60, "BOOKMOBI"u8) || At(header, 60, "TEXtREAd"u8),
            ".fb2" => IsText(header) && Trimmed(header).StartsWith("<"u8),
            ".txt" or ".md" or ".markdown" => IsText(header),
            ".mp3" => header.StartsWith("ID3"u8) || IsFrameSync(header, 0xE0),
            ".aac" => header.StartsWith("ADIF"u8) || IsFrameSync(header, 0xF0),
            ".m4a" or ".m4b" => At(header, 4, "ftyp"u8),
            ".ogg" or ".opus" => header.StartsWith("OggS"u8),
            ".flac" => header.StartsWith("fLaC"u8),
            ".wav" => header.StartsWith("RIFF"u8) && At(header, 8, "WAVE"u8),
            _ => false,
        };
    }

    private static bool At(ReadOnlySpan<byte> header, int offset, ReadOnlySpan<byte> signature) =>
        header.Length >= offset + signature.Length && header.Slice(offset, signature.Length).SequenceEqual(signature);

    private static bool IsFrameSync(ReadOnlySpan<byte> header, int mask) =>
        header.Length >= 2 && header[0] == 0xFF && (header[1] & mask) == mask;

    private static bool IsText(ReadOnlySpan<byte> header) => header.Length > 0 && !header.Contains((byte)0);

    private static ReadOnlySpan<byte> Trimmed(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith(Bom))
        {
            header = header[3..];
        }

        return header.TrimStart(" \t\r\n"u8);
    }
}
