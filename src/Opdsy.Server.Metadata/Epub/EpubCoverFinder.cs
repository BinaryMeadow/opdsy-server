using System.Text.RegularExpressions;
using VersOne.Epub;

namespace Opdsy.Server.Metadata.Epub;

internal static partial class EpubCoverFinder
{
    private const int MaxCoverPageWords = 20;
    private const int MaxCoverPageChars = 64 * 1024;

    public static async Task<byte[]?> FindAsync(EpubBookRef book)
    {
        foreach (var page in await CandidatePagesAsync(book))
        {
            var image = await ImageOnCoverPageAsync(book, page);
            if (image is not null)
            {
                return await image.ReadContentAsync();
            }
        }

        var named = book.Content.Images.Local.FirstOrDefault(i => CoverName().IsMatch(Path.GetFileNameWithoutExtension(i.Key)));
        return named is null ? null : await named.ReadContentAsync();
    }

    private static async Task<List<EpubLocalTextContentFileRef>> CandidatePagesAsync(EpubBookRef book)
    {
        var pages = new List<EpubLocalTextContentFileRef>();
        var guide = book.Schema.Package.Guide?.Items.FirstOrDefault(r => string.Equals(r.Type, "cover", StringComparison.OrdinalIgnoreCase));
        if (guide is not null && LocalFile(book.Content.Html, null, guide.Href) is { } guidePage)
        {
            pages.Add(guidePage);
        }

        var first = (await book.GetReadingOrderAsync()).FirstOrDefault();
        if (first is not null && !pages.Contains(first))
        {
            pages.Add(first);
        }

        return pages;
    }

    private static async Task<EpubLocalByteContentFileRef?> ImageOnCoverPageAsync(EpubBookRef book, EpubLocalTextContentFileRef page)
    {
        if (page.ContentFileEntry?.Length > MaxCoverPageChars)
        {
            return null;
        }

        var html = await page.ReadContentAsync();
        var words = Tag().Replace(Body().Match(html) is { Success: true } body ? body.Value : html, " ")
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        var source = ImageSource().Match(html);
        return words > MaxCoverPageWords || !source.Success
            ? null
            : LocalFile(book.Content.Images, Path.GetDirectoryName(page.Key), source.Groups["src"].Value);
    }

    private static TFile? LocalFile<TFile, TRemote>(EpubContentCollectionRef<TFile, TRemote> files, string? directory, string href)
        where TFile : EpubLocalContentFileRef
        where TRemote : EpubRemoteContentFileRef
    {
        var path = href.Split('#', '?')[0];
        if (path.Length == 0 || path.Contains("://", StringComparison.Ordinal))
        {
            return null;
        }

        var unescaped = Uri.UnescapeDataString(path);
        // A rooted href is relative to the package root, so it replaces the manifest directory.
        var key = Normalise(Path.IsPathRooted(unescaped) ? unescaped : Path.Join(directory, unescaped));
        return files.TryGetLocalFileRefByKey(key, out var file) ? file : files.Local.FirstOrDefault(f => string.Equals(Normalise(Uri.UnescapeDataString(f.Key)), key, StringComparison.OrdinalIgnoreCase));
    }

    private static string Normalise(string path)
    {
        var parts = new List<string>();
        foreach (var part in path.Replace('\\', '/').Split('/'))
        {
            if (part == "..")
            {
                if (parts.Count > 0)
                {
                    parts.RemoveAt(parts.Count - 1);
                }
            }
            else if (part.Length > 0 && part != ".")
            {
                parts.Add(part);
            }
        }

        return string.Join('/', parts);
    }

    [GeneratedRegex(@"<(?:img\b[^>]*?\bsrc|image\b[^>]*?\b(?:xlink:)?href)\s*=\s*[""'](?<src>[^""']+)[""']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImageSource();

    [GeneratedRegex(@"<body\b.*", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Body();

    [GeneratedRegex(@"<[^>]*>|&[a-z#0-9]+;", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    [GeneratedRegex(@"^(?:.*[_-])?cover(?:[_-]?(?:image|img|front))?$|_cvi_", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CoverName();
}
