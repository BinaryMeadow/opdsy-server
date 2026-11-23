namespace Opdsy.Server.Metadata.Mobi;

internal static class MobiText
{
    public const int NoCompression = 1;
    public const int PalmDoc = 2;
    public const int HuffCdic = 17480;

    public static byte[] Read(MobiFile file, long maxLength)
    {
        if (file.Encryption != 0)
        {
            throw new InvalidBookException("The MOBI book is protected by DRM.");
        }

        if (file.Version >= 8)
        {
            throw new InvalidBookException("KF8 books are not supported.");
        }

        if (file.Compression is not (NoCompression or PalmDoc))
        {
            throw new InvalidBookException("The MOBI compression is not supported.");
        }

        if (file.TextLength <= 0 || file.TextLength > maxLength || file.TextRecordCount <= 0 || file.TextRecordCount >= file.RecordCount)
        {
            throw new InvalidBookException("The MOBI text is missing or too large.");
        }

        using var output = new MemoryStream((int)file.TextLength);
        for (var i = 1; i <= file.TextRecordCount && output.Length < file.TextLength; i++)
        {
            var record = file.ReadRecord(i, maxLength) ?? throw new InvalidBookException("A MOBI text record is missing.");
            var data = record.AsSpan(0, TextSize(record, file.ExtraDataFlags));
            if (file.Compression == PalmDoc)
            {
                Decompress(data, output, file.TextLength);
            }
            else
            {
                output.Write(data);
            }
        }

        var text = output.ToArray();
        return text.Length > file.TextLength ? text[..(int)file.TextLength] : text;
    }

    internal static int TextSize(byte[] record, int flags)
    {
        var size = record.Length;
        for (var bits = flags >> 1; bits != 0 && size > 0; bits >>= 1)
        {
            if ((bits & 1) != 0)
            {
                size -= TrailingEntry(record, size);
            }
        }

        if ((flags & 1) != 0 && size > 0)
        {
            size -= (record[size - 1] & 0x3) + 1;
        }

        return Math.Max(0, size);
    }

    internal static void Decompress(ReadOnlySpan<byte> data, MemoryStream output, long maxLength)
    {
        var i = 0;
        while (i < data.Length && output.Length < maxLength)
        {
            var c = data[i++];
            if (c is >= 1 and <= 8)
            {
                var count = Math.Min(c, data.Length - i);
                output.Write(data.Slice(i, count));
                i += count;
            }
            else if (c < 0x80)
            {
                output.WriteByte(c);
            }
            else if (c >= 0xC0)
            {
                output.WriteByte((byte)' ');
                output.WriteByte((byte)(c ^ 0x80));
            }
            else if (i < data.Length)
            {
                var pair = (c << 8) | data[i++];
                var distance = (pair >> 3) & 0x7FF;
                var length = (pair & 0x7) + 3;
                if (distance == 0 || distance > output.Length)
                {
                    throw new InvalidBookException("The MOBI text is corrupt.");
                }

                var buffer = output.GetBuffer();
                for (var n = 0; n < length; n++)
                {
                    var position = output.Length;
                    output.WriteByte(buffer[position - distance]);
                    buffer = output.GetBuffer();
                }
            }
        }
    }

    private static int TrailingEntry(byte[] record, int size)
    {
        var result = 0;
        var shift = 0;
        var position = size;
        while (position > 0)
        {
            var value = record[--position];
            result |= (value & 0x7F) << shift;
            shift += 7;
            if ((value & 0x80) != 0 || shift >= 28)
            {
                break;
            }
        }

        return Math.Min(result, size);
    }
}
