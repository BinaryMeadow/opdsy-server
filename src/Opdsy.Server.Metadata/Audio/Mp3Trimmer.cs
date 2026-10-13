namespace Opdsy.Server.Metadata.Audio;

public sealed record ByteSpan(long Offset, long Length);

public sealed record AudioExcerpt(IReadOnlyList<ByteSpan> Spans, double Duration)
{
    public long Length => Spans.Sum(s => s.Length);
}

public static class Mp3Trimmer
{
    public const int MaxSyncSearch = 64 * 1024;

    private const int HeaderLength = 4;
    private const int Id3HeaderLength = 10;
    private const int TagProbeLength = 48;

    private static readonly int[] BaseRates = [44100, 48000, 32000];
    private static readonly int[] TagOffsets = [13, 21, 36];

    private static readonly int[][] Bitrates =
    [
        [0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448],
        [0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384],
        [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320],
        [0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256],
        [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160],
    ];

    public static AudioExcerpt? Trim(Stream stream, double seconds)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek || seconds <= 0)
        {
            return null;
        }

        var spans = new List<ByteSpan>();
        var tagEnd = SkipId3(stream);
        if (tagEnd > 0)
        {
            spans.Add(new ByteSpan(0, tagEnd));
        }

        var first = FindFirstFrame(stream, tagEnd);
        if (first is not { } start)
        {
            return null;
        }

        var position = IsInfoFrame(stream, start.Offset, start.Frame) ? start.Offset + start.Frame.Length : start.Offset;
        var audioStart = position;
        var duration = 0d;
        while (duration < seconds && ReadFrame(stream, position) is { } frame && position + frame.Length <= stream.Length)
        {
            position += frame.Length;
            duration += frame.Samples / (double)frame.SampleRate;
        }

        if (position == audioStart)
        {
            return null;
        }

        spans.Add(new ByteSpan(audioStart, position - audioStart));
        return new AudioExcerpt(spans, Math.Round(duration, 3));
    }

    internal static Mp3Frame? Parse(ReadOnlySpan<byte> header)
    {
        if (header.Length < HeaderLength || header[0] != 0xFF || (header[1] & 0xE0) != 0xE0)
        {
            return null;
        }

        var version = (header[1] >> 3) & 3;
        var layer = (header[1] >> 1) & 3;
        var bitrateIndex = header[2] >> 4;
        var rateIndex = (header[2] >> 2) & 3;
        if (version == 1 || layer == 0 || bitrateIndex is 0 or 15 || rateIndex == 3)
        {
            return null;
        }

        var mpeg1 = version == 3;
        var padding = (header[2] >> 1) & 1;
        var sampleRate = BaseRates[rateIndex] >> (mpeg1 ? 0 : version == 2 ? 1 : 2);
        var bitrate = Bitrates[Table(mpeg1, layer)][bitrateIndex] * 1000;
        return layer switch
        {
            3 => new Mp3Frame(((12 * bitrate / sampleRate) + padding) * 4, 384, sampleRate),
            2 => new Mp3Frame((144 * bitrate / sampleRate) + padding, 1152, sampleRate),
            _ => new Mp3Frame(((mpeg1 ? 144 : 72) * bitrate / sampleRate) + padding, mpeg1 ? 1152 : 576, sampleRate),
        };
    }

    private static int Table(bool mpeg1, int layer) => (mpeg1, layer) switch
    {
        (true, 3) => 0,
        (true, 2) => 1,
        (true, _) => 2,
        (false, 3) => 3,
        _ => 4,
    };

    private static long SkipId3(Stream stream)
    {
        Span<byte> header = stackalloc byte[Id3HeaderLength];
        long position = 0;
        while (ReadAt(stream, position, header) == Id3HeaderLength && header[0] == 'I' && header[1] == 'D' && header[2] == '3')
        {
            var size = (header[6] << 21) | (header[7] << 14) | (header[8] << 7) | header[9];
            position += Id3HeaderLength + size + ((header[5] & 0x10) != 0 ? Id3HeaderLength : 0);
        }

        return position;
    }

    private static (long Offset, Mp3Frame Frame)? FindFirstFrame(Stream stream, long from)
    {
        var limit = Math.Min(stream.Length, from + MaxSyncSearch);
        for (var position = from; position < limit; position++)
        {
            if (ReadFrame(stream, position) is not { } frame)
            {
                continue;
            }

            var next = position + frame.Length;
            if (next == stream.Length || ReadFrame(stream, next) is not null)
            {
                return (position, frame);
            }
        }

        return null;
    }

    private static bool IsInfoFrame(Stream stream, long offset, Mp3Frame frame)
    {
        Span<byte> probe = stackalloc byte[TagProbeLength];
        var read = ReadAt(stream, offset, probe[..Math.Min(TagProbeLength, frame.Length)]);
        foreach (var tagOffset in TagOffsets)
        {
            if (tagOffset + 4 > read)
            {
                continue;
            }

            var tag = probe.Slice(tagOffset, 4);
            if (tag.SequenceEqual("Xing"u8) || tag.SequenceEqual("Info"u8) || tag.SequenceEqual("VBRI"u8))
            {
                return true;
            }
        }

        return false;
    }

    private static Mp3Frame? ReadFrame(Stream stream, long position)
    {
        Span<byte> header = stackalloc byte[HeaderLength];
        return ReadAt(stream, position, header) == HeaderLength ? Parse(header) : null;
    }

    private static int ReadAt(Stream stream, long position, Span<byte> buffer)
    {
        stream.Position = position;
        return stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
    }
}

internal readonly record struct Mp3Frame(int Length, int Samples, int SampleRate);
