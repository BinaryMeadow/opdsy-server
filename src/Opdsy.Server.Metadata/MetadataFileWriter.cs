using System.Globalization;
using System.Text.RegularExpressions;
using Opdsy.Server.Metadata.Audio;
using Opdsy.Server.Metadata.Comics;
using Opdsy.Server.Metadata.Epub;
using Opdsy.Server.Metadata.FictionBook;
using Opdsy.Server.Metadata.Pdf;

namespace Opdsy.Server.Metadata;

public static partial class MetadataFileWriter
{
    private static readonly HashSet<string> Kindle = new(StringComparer.OrdinalIgnoreCase) { ".mobi", ".azw", ".azw3", ".kfx", ".prc" };
    private static readonly HashSet<string> ReadOnlyArchives = new(StringComparer.OrdinalIgnoreCase) { ".cbr", ".cb7", ".cbt" };

    public static bool Supports(string path) =>
        EpubMetadataWriter.Supports(path) || ComicInfoWriter.Supports(path) || Fb2MetadataWriter.Supports(path)
        || PdfMetadataWriter.Supports(path) || AudioMetadataWriter.Supports(path);

    public static bool IsAudio(string path) => AudioMetadataWriter.Supports(path);

    public static string UnsupportedReason(IEnumerable<string> paths)
    {
        var extensions = paths.Select(Path.GetExtension).ToList();
        if (extensions.Exists(e => e is not null && Kindle.Contains(e)))
        {
            return "Kindle files (MOBI, AZW and AZW3) use a closed format that OPDSy cannot rewrite safely. Apply the suggestion to OPDSy only instead.";
        }

        if (extensions.Exists(e => e is not null && ReadOnlyArchives.Contains(e)))
        {
            return "CBR, CB7 and CBT archives cannot be rewritten by OPDSy. Convert the comic to CBZ, or apply the suggestion to OPDSy only instead.";
        }

        return "OPDSy can write metadata into EPUB, CBZ, FB2, PDF, M4B, M4A and MP3 files. Apply the suggestion to OPDSy only instead.";
    }

    public static Task<IReadOnlyList<string>> WriteAsync(string path, BookMetadataUpdate update, bool groupedTrack, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(update);
        if (EpubMetadataWriter.Supports(path))
        {
            return EpubMetadataWriter.WriteAsync(path, update, cancellationToken);
        }

        if (ComicInfoWriter.Supports(path))
        {
            return ComicInfoWriter.WriteAsync(path, update, cancellationToken);
        }

        if (Fb2MetadataWriter.Supports(path))
        {
            return Fb2MetadataWriter.WriteAsync(path, update, cancellationToken);
        }

        if (PdfMetadataWriter.Supports(path))
        {
            return PdfMetadataWriter.WriteAsync(path, update, cancellationToken);
        }

        return AudioMetadataWriter.Supports(path)
            ? AudioMetadataWriter.WriteAsync(path, update, groupedTrack, cancellationToken)
            : throw new InvalidBookException(UnsupportedReason([path]));
    }

    internal static async Task<T> ReplaceAsync<T>(string path, Func<string, Task<T>> write, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var temp = Path.Combine(directory, $".{Path.GetFileName(path)}.opdsy-{Guid.NewGuid():N}.tmp");
        try
        {
            var result = await write(temp);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temp, path, overwrite: true);
            return result;
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    internal static async Task CopyAsync(string source, string target, CancellationToken cancellationToken)
    {
        await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await input.CopyToAsync(output, cancellationToken);
    }

    internal static string Number(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    internal static IReadOnlyList<string> Paragraphs(string? html) =>
        html is null
            ? []
            : [.. ParagraphBreak().Split(html).Select(DescriptionSanitiser.ToPlainText).OfType<string>()];

    internal static string? PlainText(string? html) =>
        Paragraphs(html) is { Count: > 0 } paragraphs ? string.Join("\n\n", paragraphs) : null;

    [GeneratedRegex(@"</p\s*>|<br\s*/?>|</div\s*>|</blockquote\s*>|</li\s*>|</h[1-6]\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex ParagraphBreak();
}
