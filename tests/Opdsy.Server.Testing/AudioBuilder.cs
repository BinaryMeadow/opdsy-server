using ATL;

namespace Opdsy.Server.Testing;

public sealed class AudioBuilder
{
    private const int FrameLength = 417;
    private const int LowBitrateFrameLength = 36;

    public string? Title { get; set; }
    public string? Album { get; set; }
    public string? Artist { get; set; }
    public string? Composer { get; set; }
    public string? Comment { get; set; }
    public string? Genre { get; set; }
    public int? TrackNumber { get; set; }
    public int? DiscNumber { get; set; }
    public int Frames { get; set; } = 120;
    public byte[]? Cover { get; set; }
    public bool LowBitrate { get; set; }
    public List<(string Title, uint StartMs)> Chapters { get; } = [];

    public static byte[] RawMp3(int frames)
    {
        var data = new byte[frames * FrameLength];
        for (var i = 0; i < frames; i++)
        {
            var offset = i * FrameLength;
            data[offset] = 0xFF;
            data[offset + 1] = 0xFB;
            data[offset + 2] = 0x90;
            data[offset + 3] = 0x64;
        }

        return data;
    }

    public static byte[] LowBitrateMp3(int frames)
    {
        var data = new byte[frames * LowBitrateFrameLength];
        for (var i = 0; i < frames; i++)
        {
            var offset = i * LowBitrateFrameLength;
            data[offset] = 0xFF;
            data[offset + 1] = 0xF3;
            data[offset + 2] = 0x18;
            data[offset + 3] = 0xC0;
        }

        return data;
    }

    public string WriteTo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, LowBitrate ? LowBitrateMp3(Frames) : RawMp3(Frames));
        var track = new Track(path)
        {
            Title = Title,
            Album = Album,
            Artist = Artist,
            Composer = Composer,
            Comment = Comment,
            Genre = Genre,
        };
        if (TrackNumber is { } number)
        {
            track.TrackNumber = number;
        }

        if (DiscNumber is { } disc)
        {
            track.DiscNumber = disc;
        }

        if (Cover is not null)
        {
            track.EmbeddedPictures.Add(PictureInfo.fromBinaryData(Cover, PictureInfo.PIC_TYPE.Front));
        }

        if (Chapters.Count > 0)
        {
            track.Chapters = [.. Chapters.Select((c, i) => new ChapterInfo
            {
                Title = c.Title,
                StartTime = c.StartMs,
                EndTime = i + 1 < Chapters.Count ? Chapters[i + 1].StartMs : (uint)(track.DurationMs > 0 ? track.DurationMs : c.StartMs + 1),
                UniqueID = $"ch{i}",
            })];
        }

        if (!track.Save())
        {
            throw new InvalidOperationException("The audio fixture could not be tagged.");
        }

        return path;
    }
}
