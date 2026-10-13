namespace Opdsy.Server.Metadata;

public static class MediaTypes
{
    public const string Epub = "application/epub+zip";
    public const string Pdf = "application/pdf";
    public const string Mobi = "application/x-mobipocket-ebook";
    public const string Kindle = "application/vnd.amazon.ebook";
    public const string FictionBook = "application/x-fictionbook+xml";
    public const string Markdown = "text/markdown";
    public const string PlainText = "text/plain";
    public const string ComicZip = "application/vnd.comicbook+zip";
    public const string ComicRar = "application/vnd.comicbook-rar";
    public const string Comic7z = "application/x-cb7";
    public const string ComicTar = "application/x-cbt";

    public static bool IsAudio(string? mediaType) =>
        mediaType is not null && mediaType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase);

    public static bool IsComic(string? mediaType) =>
        mediaType is ComicZip or ComicRar or Comic7z or ComicTar;
}
