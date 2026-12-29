namespace Opdsy.Server.Opds;

public sealed record ResolvedPublicationFile(int LibraryId, string FullPath, string MediaType, string FileName, long Length, DateTimeOffset LastModified, string? ContentHash);

public interface IPublicationFileResolver
{
    Task<ResolvedPublicationFile?> ResolveAsync(int publicationId, int fileId, CancellationToken cancellationToken);

    /// <summary>Finds the file that took over from a file record that no longer exists, for example after a book was re-imported.</summary>
    Task<ResolvedPublicationFileId?> FindReplacementAsync(int publicationId, int fileId, CancellationToken cancellationToken) =>
        Task.FromResult<ResolvedPublicationFileId?>(null);
}

public sealed record ResolvedPublicationFileId(int LibraryId, int FileId);

public sealed record CoverImageFile(string FullPath, string MediaType);

public interface ICoverImageSource
{
    Task<CoverImageFile?> OpenAsync(int publicationId, string rel, CancellationToken cancellationToken);
}

public sealed record PageDescriptor(string MediaType, int? Width, int? Height);

public sealed record PageImage(byte[] Data, string MediaType, int? Width, int? Height)
{
    public Stream? Content { get; init; }
}

public interface IPublicationPageSource
{
    int NormaliseWidth(int requested);

    Task<IReadOnlyList<PageDescriptor>?> ListAsync(int libraryFileId, CancellationToken cancellationToken);

    Task<PageImage?> GetAsync(int libraryFileId, int index, int? maxWidth, CancellationToken cancellationToken);

    Task<PageImage?> GetCompatibleAsync(int libraryFileId, int index, int? maxWidth, CancellationToken cancellationToken);
}

public sealed record AudiobookChapter(string Title, double Start);

public sealed record AudioSpan(long Offset, long Length);

public sealed record AudioExcerptDescriptor(IReadOnlyList<AudioSpan> Spans, double Duration);

public interface IAudiobookSource
{
    Task<IReadOnlyList<AudiobookChapter>> ChaptersAsync(int publicationId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<int, string>> PathsAsync(IReadOnlyCollection<int> fileIds, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<int, uint>> ChecksumsAsync(IReadOnlyCollection<int> fileIds, CancellationToken cancellationToken);

    Task<AudioExcerptDescriptor?> ExcerptAsync(string fullPath, string mediaType, double seconds, CancellationToken cancellationToken);
}

public sealed record EpubBookSpineItem(string Href, string MediaType, bool Linear, long Size = 0);

public sealed record EpubBookTocEntry(string Label, string Href, int Depth);

public sealed record EpubBookStructure(string? Title, string? Direction, IReadOnlyList<EpubBookSpineItem> Spine, IReadOnlyList<EpubBookTocEntry> Toc);

public sealed record EpubBookResource(byte[] Content, string MediaType);

public interface IEpubContentSource
{
    Task<EpubBookStructure?> StructureAsync(string fullPath, CancellationToken cancellationToken);

    Task<EpubBookResource?> ResourceAsync(string fullPath, string entryPath, CancellationToken cancellationToken);
}
