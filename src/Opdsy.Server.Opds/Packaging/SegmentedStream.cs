using Microsoft.Win32.SafeHandles;

namespace Opdsy.Server.Opds.Packaging;

internal abstract record StreamSegment
{
    public abstract long Length { get; }
}

internal sealed record MemorySegment(ReadOnlyMemory<byte> Data) : StreamSegment
{
    public override long Length => Data.Length;
}

internal sealed record FileSegment(string Path, long Offset, long Size) : StreamSegment
{
    public override long Length => Size;
}

internal sealed class SegmentedStream : Stream
{
    private readonly StreamSegment[] segments;
    private readonly long[] starts;
    private readonly Dictionary<string, SafeFileHandle> handles = new(StringComparer.Ordinal);
    private readonly long length;
    private long position;

    public SegmentedStream(IEnumerable<StreamSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        this.segments = [.. segments.Where(s => s.Length > 0)];
        starts = new long[this.segments.Length];
        for (var i = 0; i < this.segments.Length; i++)
        {
            starts[i] = length;
            length += this.segments[i].Length;
        }
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => length;

    public override long Position
    {
        get => position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        var total = 0;
        while (total < buffer.Length && position < length)
        {
            var (segment, within, count) = Next(buffer.Length - total);
            var target = buffer.Slice(total, count);
            var read = segment is FileSegment file
                ? RandomAccess.Read(Handle(file.Path), target, file.Offset + within)
                : Copy((MemorySegment)segment, within, target);
            Advance(read);
            total += read;
        }

        return total;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var total = 0;
        while (total < buffer.Length && position < length)
        {
            var (segment, within, count) = Next(buffer.Length - total);
            var target = buffer.Slice(total, count);
            var read = segment is FileSegment file
                ? await RandomAccess.ReadAsync(Handle(file.Path), target, file.Offset + within, cancellationToken)
                : Copy((MemorySegment)segment, within, target.Span);
            Advance(read);
            total += read;
        }

        return total;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => position + offset,
            _ => length + offset,
        };
        return position;
    }

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var handle in handles.Values)
            {
                handle.Dispose();
            }

            handles.Clear();
        }

        base.Dispose(disposing);
    }

    private (StreamSegment Segment, long Within, int Count) Next(int wanted)
    {
        var index = Array.BinarySearch(starts, position);
        if (index < 0)
        {
            index = ~index - 1;
        }

        var segment = segments[index];
        var within = position - starts[index];
        return (segment, within, (int)Math.Min(wanted, segment.Length - within));
    }

    private void Advance(int read)
    {
        if (read <= 0)
        {
            throw new IOException("A packaged file is shorter than expected.");
        }

        position += read;
    }

    private static int Copy(MemorySegment segment, long within, Span<byte> target)
    {
        segment.Data.Span.Slice((int)within, target.Length).CopyTo(target);
        return target.Length;
    }

    private SafeFileHandle Handle(string path)
    {
        if (!handles.TryGetValue(path, out var handle))
        {
            handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.Asynchronous);
            handles[path] = handle;
        }

        return handle;
    }
}
