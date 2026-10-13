using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Metadata;
using Opdsy.Server.Metadata.Audio;

namespace Opdsy.Server.Library.Audiobooks;

public sealed class AudiobookService(OpdsyDbContext db)
{
    public const string Mp3MediaType = "audio/mpeg";

    public async Task<IReadOnlyList<BookChapter>> ChaptersAsync(int publicationId, CancellationToken cancellationToken)
    {
        var json = await db.Publications.AsNoTracking()
            .Where(p => p.Id == publicationId)
            .Select(p => p.ExtractedMetadata)
            .FirstOrDefaultAsync(cancellationToken);
        return LibraryJsonContext.ReadMetadata(json).Chapters;
    }

    public async Task<IReadOnlyDictionary<int, uint>> ChecksumsAsync(IReadOnlyCollection<int> fileIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileIds);
        var files = await db.LibraryFiles.Include(f => f.Library)
            .Where(f => fileIds.Contains(f.Id) && !f.IsMissing)
            .ToListAsync(cancellationToken);
        var result = new Dictionary<int, uint>();
        foreach (var file in files)
        {
            if (file.Crc32 is null && file.Library is not null && Directory.Exists(file.Library.RootPath)
                && new PathGuard(file.Library.RootPath).TryResolve(file.RelativePath, out var fullPath))
            {
                file.Crc32 = await ComputeAsync(fullPath, file.Length, file.LastModified, cancellationToken);
            }

            if (file.Crc32 is { } crc)
            {
                result[file.Id] = (uint)crc;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public static Task<AudioExcerpt?> ExcerptAsync(string fullPath, string mediaType, double seconds, CancellationToken cancellationToken)
    {
        if (!string.Equals(mediaType, Mp3MediaType, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
        {
            return Task.FromResult<AudioExcerpt?>(null);
        }

        return Task.Run(() =>
        {
            using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 16 * 1024);
            return Mp3Trimmer.Trim(stream, seconds);
        }, cancellationToken);
    }

    private static async Task<long?> ComputeAsync(string fullPath, long length, DateTimeOffset lastModified, CancellationToken cancellationToken)
    {
        var info = new FileInfo(fullPath);
        if (!info.Exists || info.Length != length || new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero) != lastModified)
        {
            return null;
        }

        await using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return await Crc32.ComputeAsync(stream, cancellationToken);
    }
}
