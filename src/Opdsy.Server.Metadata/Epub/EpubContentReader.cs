using System.IO.Compression;
using System.Xml.Linq;

namespace Opdsy.Server.Metadata.Epub;

public sealed record EpubSpineItem(string Href, string MediaType, bool Linear, long Size = 0);

public sealed record EpubTocEntry(string Label, string Href, int Depth);

public sealed record EpubStructure(string? Title, string? Direction, IReadOnlyList<EpubSpineItem> Spine, IReadOnlyList<EpubTocEntry> Toc);

public sealed record EpubResource(byte[] Content, string MediaType);

public sealed class EpubContentReader(FormatLimits limits)
{
    private const int MaxTocEntries = 5000;
    private const int MaxPackages = 64;
    private static readonly XNamespace Opf = "http://www.idpf.org/2007/opf";
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace Ncx = "http://www.daisy.org/z3986/2005/ncx/";
    private static readonly XNamespace Xhtml = "http://www.w3.org/1999/xhtml";
    private static readonly XNamespace Ops = "http://www.idpf.org/2007/ops";
    private static readonly XNamespace Container = "urn:oasis:names:tc:opendocument:xmlns:container";

    private static readonly Dictionary<string, string> ExtensionTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".xhtml"] = "application/xhtml+xml",
        [".html"] = "application/xhtml+xml",
        [".htm"] = "application/xhtml+xml",
        [".css"] = "text/css",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".svg"] = "image/svg+xml",
        [".otf"] = "font/otf",
        [".ttf"] = "font/ttf",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
        [".mp3"] = "audio/mpeg",
        [".m4a"] = "audio/mp4",
        [".mp4"] = "video/mp4",
        [".xml"] = "application/xml",
        [".ncx"] = "application/x-dtbncx+xml",
        [".opf"] = "application/oebps-package+xml",
    };

    private static readonly HashSet<string> SafeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/xhtml+xml",
        "text/html",
        "text/css",
        "image/jpeg",
        "image/png",
        "image/gif",
        "image/webp",
        "image/svg+xml",
        "font/otf",
        "font/ttf",
        "font/woff",
        "font/woff2",
        "application/font-woff",
        "application/vnd.ms-opentype",
        "application/x-font-ttf",
        "application/x-font-otf",
        "audio/mpeg",
        "audio/mp4",
        "video/mp4",
    };

    private readonly Lock packagesGate = new();
    private readonly Dictionary<PackageKey, Dictionary<string, string?>> packages = [];
    private readonly Queue<PackageKey> packageOrder = new();

    public EpubContentReader()
        : this(FormatLimits.Default)
    {
    }

    public EpubStructure ReadStructure(string path)
    {
        using var stream = BookFiles.OpenSync(path);
        EpubBookReader.Validate(stream, limits);
        using var zip = Open(stream);
        var opfPath = RootFile(zip);
        var opf = Load(zip, opfPath);
        var package = opf.Root ?? throw new InvalidBookException("The EPUB package document is empty.");
        var manifest = Manifest(package, opfPath);
        var spineElement = package.Element(Opf + "spine");
        var spine = spineElement?.Elements(Opf + "itemref")
            .Select(r => (Ref: (string?)r.Attribute("idref"), Linear: !string.Equals((string?)r.Attribute("linear"), "no", StringComparison.OrdinalIgnoreCase)))
            .Where(r => r.Ref is not null && manifest.ContainsKey(r.Ref))
            .Select(r => Spine(manifest[r.Ref!].Href, manifest[r.Ref!].Type, r.Linear) with { Size = EntrySize(zip, manifest[r.Ref!].Href) })
            .ToList() ?? [];
        var title = package.Element(Opf + "metadata")?.Element(Dc + "title")?.Value.Trim();
        var direction = (string?)spineElement?.Attribute("page-progression-direction");
        return new EpubStructure(string.IsNullOrEmpty(title) ? null : title, direction, spine, Toc(zip, manifest, (string?)spineElement?.Attribute("toc")));
    }

    private static Dictionary<string, ManifestItem> Manifest(XElement package, string opfPath)
    {
        var items = new Dictionary<string, ManifestItem>(StringComparer.Ordinal);
        foreach (var item in package.Element(Opf + "manifest")?.Elements(Opf + "item") ?? [])
        {
            var id = (string?)item.Attribute("id");
            var href = Resolve(opfPath, (string?)item.Attribute("href"));
            if (id is not null && href is not null)
            {
                items.TryAdd(id, new ManifestItem(href, (string?)item.Attribute("media-type"), (string?)item.Attribute("properties")));
            }
        }

        return items;
    }

    private static List<EpubTocEntry> Toc(ZipArchive zip, Dictionary<string, ManifestItem> manifest, string? ncxId)
    {
        var nav = manifest.Values.FirstOrDefault(i => i.Properties?.Split(' ').Contains("nav", StringComparer.Ordinal) == true);
        var toc = nav is null ? [] : NavToc(zip, nav.Href);
        if (toc.Count == 0 && ncxId is not null && manifest.TryGetValue(ncxId, out var ncx))
        {
            toc = NcxToc(zip, ncx.Href);
        }

        return toc;
    }

    private sealed record ManifestItem(string Href, string? Type, string? Properties);

    public EpubResource? ReadResource(string path, string entryPath)
    {
        if (!IsSafePath(entryPath))
        {
            return null;
        }

        using var stream = BookFiles.OpenSync(path);
        var key = new PackageKey(Path.GetFullPath(path), stream.Length, File.GetLastWriteTimeUtc(path));
        var types = KnownPackage(key);
        if (types is null)
        {
            EpubBookReader.Validate(stream, limits);
        }

        using var zip = Open(stream);
        var entry = zip.GetEntry(entryPath);
        if (entry is null || entry.FullName.EndsWith('/'))
        {
            return null;
        }

        types ??= Remember(key, ManifestTypes(zip));
        var type = types.GetValueOrDefault(entryPath) ?? TypeOf(entryPath);
        if (!SafeTypes.Contains(type))
        {
            return null;
        }

        ArchiveGuard.CheckEntry(entry.Length, entry.CompressedLength, limits);
        using var source = entry.Open();
        var content = LimitedReadStream.ReadAll(source, ArchiveGuard.ReadLimit(entry.Length, entry.CompressedLength, limits.MaxPageBytes, limits));
        return new EpubResource(content, type);
    }

    public static bool IsSafePath(string? entryPath) =>
        !string.IsNullOrEmpty(entryPath)
        && entryPath.Length <= 1024
        && !entryPath.StartsWith('/')
        && !entryPath.Contains('\\', StringComparison.Ordinal)
        && !entryPath.Contains(':', StringComparison.Ordinal)
        && !entryPath.Contains('\0', StringComparison.Ordinal)
        && !entryPath.Split('/').Any(s => s is ".." or "." or "")
        && !entryPath.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase);

    private static ZipArchive Open(Stream stream)
    {
        stream.Position = 0;
        try
        {
            return new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidBookException("The EPUB is not a valid ZIP archive.", ex);
        }
    }

    private static string RootFile(ZipArchive zip)
    {
        var container = Load(zip, "META-INF/container.xml");
        var path = (string?)container.Descendants(Container + "rootfile").FirstOrDefault()?.Attribute("full-path");
        return string.IsNullOrWhiteSpace(path) ? throw new InvalidBookException("The EPUB container has no package document.") : path;
    }

    private static XDocument Load(ZipArchive zip, string entryPath)
    {
        var entry = zip.GetEntry(entryPath) ?? throw new InvalidBookException("An EPUB document is missing.");
        try
        {
            using var stream = entry.Open();
            return SecureXml.Load(stream);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidBookException("The EPUB contains a corrupt entry.", ex);
        }
    }

    private static Dictionary<string, string?> ManifestTypes(ZipArchive zip)
    {
        var opfPath = RootFile(zip);
        var opf = Load(zip, opfPath);
        var types = new Dictionary<string, string?>(StringComparer.Ordinal);
        var items = (opf.Root?.Element(Opf + "manifest")?.Elements(Opf + "item") ?? [])
            .Select(item => (Href: Resolve(opfPath, (string?)item.Attribute("href")), Type: (string?)item.Attribute("media-type")))
            .Where(item => item.Href is not null);
        foreach (var (href, type) in items)
        {
            types.TryAdd(href!, type);
        }

        return types;
    }

    private Dictionary<string, string?>? KnownPackage(PackageKey key)
    {
        lock (packagesGate)
        {
            return packages.GetValueOrDefault(key);
        }
    }

    private Dictionary<string, string?> Remember(PackageKey key, Dictionary<string, string?> types)
    {
        lock (packagesGate)
        {
            if (packages.TryAdd(key, types))
            {
                packageOrder.Enqueue(key);
                while (packageOrder.Count > MaxPackages)
                {
                    packages.Remove(packageOrder.Dequeue());
                }
            }
        }

        return types;
    }

    private readonly record struct PackageKey(string Path, long Length, DateTime LastWrite);

    private static List<EpubTocEntry> NavToc(ZipArchive zip, string navPath)
    {
        XDocument document;
        try
        {
            document = Load(zip, navPath);
        }
        catch (InvalidBookException)
        {
            return [];
        }

        var navs = document.Descendants(Xhtml + "nav").ToList();
        var toc = navs.FirstOrDefault(n => ((string?)n.Attribute(Ops + "type"))?.Split(' ').Contains("toc", StringComparer.Ordinal) == true) ?? navs.FirstOrDefault();
        var list = toc?.Element(Xhtml + "ol");
        var entries = new List<EpubTocEntry>();
        if (list is not null)
        {
            Walk(list, 0);
        }

        return entries;

        void Walk(XElement ol, int depth)
        {
            foreach (var li in ol.Elements(Xhtml + "li"))
            {
                if (entries.Count >= MaxTocEntries)
                {
                    return;
                }

                var anchor = li.Element(Xhtml + "a");
                var href = Resolve(navPath, (string?)anchor?.Attribute("href"));
                var label = Normalise((anchor ?? li.Element(Xhtml + "span"))?.Value);
                if (href is not null && label.Length > 0)
                {
                    entries.Add(new EpubTocEntry(label, href, depth));
                }

                if (li.Element(Xhtml + "ol") is { } child)
                {
                    Walk(child, depth + 1);
                }
            }
        }
    }

    private static List<EpubTocEntry> NcxToc(ZipArchive zip, string ncxPath)
    {
        XDocument document;
        try
        {
            document = Load(zip, ncxPath);
        }
        catch (InvalidBookException)
        {
            return [];
        }

        var entries = new List<EpubTocEntry>();
        if (document.Root?.Element(Ncx + "navMap") is { } map)
        {
            Walk(map, 0);
        }

        return entries;

        void Walk(XElement parent, int depth)
        {
            foreach (var point in parent.Elements(Ncx + "navPoint"))
            {
                if (entries.Count >= MaxTocEntries)
                {
                    return;
                }

                var label = Normalise(point.Element(Ncx + "navLabel")?.Element(Ncx + "text")?.Value);
                var href = Resolve(ncxPath, (string?)point.Element(Ncx + "content")?.Attribute("src"));
                if (href is not null && label.Length > 0)
                {
                    entries.Add(new EpubTocEntry(label, href, depth));
                }

                Walk(point, depth + 1);
            }
        }
    }

    private static string Normalise(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    internal static string? Resolve(string basePath, string? href)
    {
        if (string.IsNullOrWhiteSpace(href) || href.Contains("://", StringComparison.Ordinal) || href.StartsWith('/'))
        {
            return null;
        }

        var hash = href.IndexOf('#', StringComparison.Ordinal);
        var fragment = hash >= 0 ? href[hash..] : string.Empty;
        var relative = Uri.UnescapeDataString(hash >= 0 ? href[..hash] : href);
        var slash = basePath.LastIndexOf('/');
        var segments = new List<string>(slash > 0 ? basePath[..slash].Split('/') : []);
        if (relative.Length == 0)
        {
            return basePath + fragment;
        }

        foreach (var segment in relative.Split('/'))
        {
            if (segment is "" or ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (segments.Count == 0)
                {
                    return null;
                }

                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        return segments.Count == 0 ? null : string.Join('/', segments) + fragment;
    }

    private static EpubSpineItem Spine(string href, string? type, bool linear) => new(href, type ?? TypeOf(href), linear);

    private static long EntrySize(ZipArchive zip, string href) =>
        (zip.GetEntry(href) ?? zip.GetEntry(Uri.UnescapeDataString(href)))?.Length ?? 0;

    private static string TypeOf(string path) =>
        ExtensionTypes.TryGetValue(Path.GetExtension(path), out var type) ? type : "application/octet-stream";
}
