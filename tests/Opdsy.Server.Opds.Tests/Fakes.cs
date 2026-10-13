using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Opds.Tests;

internal sealed class FakeFileResolver(OpdsyDbContext db) : IPublicationFileResolver
{
    public async Task<ResolvedPublicationFile?> ResolveAsync(int publicationId, int fileId, CancellationToken cancellationToken)
    {
        var file = await db.LibraryFiles.AsNoTracking().Include(f => f.Library)
            .FirstOrDefaultAsync(f => f.Id == fileId && f.PublicationId == publicationId && !f.IsMissing, cancellationToken);
        return file?.Library is null
            ? null
            : new ResolvedPublicationFile(file.LibraryId, Path.Combine(file.Library.RootPath, file.RelativePath), file.MediaType, Path.GetFileName(file.RelativePath), file.Length, file.LastModified, file.ContentHash);
    }
}

internal sealed class FakeCoverSource(string directory) : ICoverImageSource
{
    public Task<CoverImageFile?> OpenAsync(int publicationId, string rel, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, $"{publicationId}-{rel}.png");
        return Task.FromResult(File.Exists(path) ? new CoverImageFile(path, "image/png") : null);
    }

    public static void Write(string directory, int publicationId, string rel, int width, int height) =>
        File.WriteAllBytes(Path.Combine(directory, $"{publicationId}-{rel}.png"), TestImages.Png(width, height));
}

internal static class Seed
{
    public static readonly DateTimeOffset Time = new(2025, 3, 4, 5, 6, 7, TimeSpan.Zero);

    public static Library Library(OpdsyDbContext db, string name, string root, bool offline = false)
    {
        Directory.CreateDirectory(root);
        var library = new Library { Name = name, RootPath = root, CreatedAt = Time, IsOffline = offline };
        db.Libraries.Add(library);
        return library;
    }

    public static Publication Book(OpdsyDbContext db, Library library, string title, int number, string? sortTitle = null)
    {
        var relative = $"book-{number:D5}.epub";
        var content = new byte[1000 + number];
        File.WriteAllBytes(Path.Combine(library.RootPath, relative), content);
        var publication = new Publication
        {
            Identifier = $"urn:uuid:00000000-0000-0000-0000-{number:D12}",
            Title = title,
            SortTitle = sortTitle ?? title,
            Modified = Time.AddMinutes(number),
            Added = Time,
        };
        publication.Files.Add(new LibraryFile
        {
            Library = library,
            RelativePath = relative,
            MediaType = "application/epub+zip",
            Length = content.Length,
            LastModified = Time,
            ContentHash = $"hash{number:D5}",
        });
        db.Publications.Add(publication);
        return publication;
    }
}

internal sealed class FakePageSource : IPublicationPageSource
{
    public const int PageCount = 12;

    private int requests;

    public int Requests => Volatile.Read(ref requests);

    public HashSet<int> Unreadable { get; } = [];

    public string MediaType { get; set; } = "image/png";

    public static int WidthOf(int index) => 400 + index;

    public int NormaliseWidth(int requested) => requested >= 320 ? 320 : 160;

    public Task<IReadOnlyList<PageDescriptor>?> ListAsync(int libraryFileId, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref requests);
        IReadOnlyList<PageDescriptor>? pages = Unreadable.Contains(libraryFileId)
            ? null
            : [.. Enumerable.Range(0, PageCount).Select(i => new PageDescriptor(MediaType, i == 1 ? null : WidthOf(i), 600))];
        return Task.FromResult(pages);
    }

    public Task<PageImage?> GetAsync(int libraryFileId, int index, int? maxWidth, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref requests);
        if (Unreadable.Contains(libraryFileId) || index >= PageCount)
        {
            return Task.FromResult<PageImage?>(null);
        }

        var width = maxWidth is { } max ? Math.Min(max, WidthOf(index)) : WidthOf(index);
        return Task.FromResult<PageImage?>(new PageImage(TestImages.Png(width, 60), MediaType, width, 60));
    }

    public async Task<PageImage?> GetCompatibleAsync(int libraryFileId, int index, int? maxWidth, CancellationToken cancellationToken)
    {
        var image = await GetAsync(libraryFileId, index, maxWidth, cancellationToken);
        return image is not null && MediaType == "image/webp" ? image with { MediaType = "image/png" } : image;
    }
}

internal sealed class AudiobookFakeState
{
    public System.Collections.Concurrent.ConcurrentDictionary<int, IReadOnlyList<AudiobookChapter>> Chapters { get; } = [];

    public System.Collections.Concurrent.ConcurrentDictionary<int, bool> Unchecked { get; } = [];
}

internal sealed class FakeAudiobookSource(OpdsyDbContext db, AudiobookFakeState state) : IAudiobookSource
{
    public Task<IReadOnlyList<AudiobookChapter>> ChaptersAsync(int publicationId, CancellationToken cancellationToken) =>
        Task.FromResult(state.Chapters.TryGetValue(publicationId, out var chapters) ? chapters : []);

    public async Task<IReadOnlyDictionary<int, string>> PathsAsync(IReadOnlyCollection<int> fileIds, CancellationToken cancellationToken)
    {
        var files = await db.LibraryFiles.AsNoTracking().Include(f => f.Library).Where(f => fileIds.Contains(f.Id)).ToListAsync(cancellationToken);
        return files.ToDictionary(f => f.Id, f => Path.Combine(f.Library!.RootPath, f.RelativePath));
    }

    public async Task<IReadOnlyDictionary<int, uint>> ChecksumsAsync(IReadOnlyCollection<int> fileIds, CancellationToken cancellationToken)
    {
        var paths = await PathsAsync(fileIds, cancellationToken);
        var result = new Dictionary<int, uint>();
        foreach (var (id, path) in paths)
        {
            if (state.Unchecked.ContainsKey(id))
            {
                continue;
            }

            result[id] = Packaging.Crc.Compute(await File.ReadAllBytesAsync(path, cancellationToken));
        }

        return result;
    }

    public Task<AudioExcerptDescriptor?> ExcerptAsync(string fullPath, string mediaType, double seconds, CancellationToken cancellationToken)
    {
        var length = new FileInfo(fullPath).Length;
        return Task.FromResult<AudioExcerptDescriptor?>(mediaType == "audio/mpeg"
            ? new AudioExcerptDescriptor([new AudioSpan(0, 10), new AudioSpan(20, Math.Min(100, length - 20))], seconds)
            : null);
    }
}
