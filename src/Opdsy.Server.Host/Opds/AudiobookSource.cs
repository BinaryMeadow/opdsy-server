using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Audiobooks;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Opds;

namespace Opdsy.Server.Host.Opds;

internal sealed class AudiobookSource(OpdsyDbContext db, AudiobookService audiobooks) : IAudiobookSource
{
    public async Task<IReadOnlyList<AudiobookChapter>> ChaptersAsync(int publicationId, CancellationToken cancellationToken)
    {
        var chapters = await audiobooks.ChaptersAsync(publicationId, cancellationToken);
        return [.. chapters.Select(c => new AudiobookChapter(c.Title, c.Start))];
    }

    public async Task<IReadOnlyDictionary<int, string>> PathsAsync(IReadOnlyCollection<int> fileIds, CancellationToken cancellationToken)
    {
        var files = await db.LibraryFiles.AsNoTracking().Include(f => f.Library)
            .Where(f => fileIds.Contains(f.Id) && !f.IsMissing)
            .ToListAsync(cancellationToken);
        var paths = new Dictionary<int, string>();
        foreach (var file in files)
        {
            if (file.Library is { IsOffline: false } library && Directory.Exists(library.RootPath)
                && new PathGuard(library.RootPath).TryResolve(file.RelativePath, out var fullPath))
            {
                paths[file.Id] = fullPath;
            }
        }

        return paths;
    }

    public Task<IReadOnlyDictionary<int, uint>> ChecksumsAsync(IReadOnlyCollection<int> fileIds, CancellationToken cancellationToken) =>
        audiobooks.ChecksumsAsync(fileIds, cancellationToken);

    public async Task<AudioExcerptDescriptor?> ExcerptAsync(string fullPath, string mediaType, double seconds, CancellationToken cancellationToken)
    {
        var excerpt = await AudiobookService.ExcerptAsync(fullPath, mediaType, seconds, cancellationToken);
        return excerpt is null ? null : new AudioExcerptDescriptor([.. excerpt.Spans.Select(s => new AudioSpan(s.Offset, s.Length))], excerpt.Duration);
    }
}
