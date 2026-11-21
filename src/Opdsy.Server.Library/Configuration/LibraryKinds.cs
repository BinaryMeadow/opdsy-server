using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Library.Configuration;

public static class LibraryKinds
{
    private static readonly string[] BookExtensions = ["epub", "mobi", "azw", "azw3", "pdf", "txt", "md", "markdown"];
    private static readonly string[] ComicExtensions = ["cbz", "cbr", "cb7", "cbt", "pdf"];
    private static readonly string[] AudioExtensions = ["m4b", "m4a", "mp3", "ogg", "opus", "flac", "aac", "wav"];
    private static readonly string[] PdfExtensions = ["pdf"];

    public static IReadOnlyList<string> Extensions(LibraryKind kind) => kind switch
    {
        LibraryKind.Books => BookExtensions,
        LibraryKind.Comics => ComicExtensions,
        LibraryKind.Audiobooks => AudioExtensions,
        LibraryKind.Pdfs => PdfExtensions,
        _ => [],
    };

    public static IReadOnlyList<string> Include(LibraryKind kind, IReadOnlyList<string> include)
    {
        ArgumentNullException.ThrowIfNull(include);
        return include.Count > 0 ? include : [.. Extensions(kind).Select(extension => "**/*." + extension)];
    }
}
