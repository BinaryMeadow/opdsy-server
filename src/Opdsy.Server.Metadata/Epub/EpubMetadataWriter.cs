using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Opdsy.Server.Metadata.Epub;

public sealed record EpubMetadataUpdate
{
    public string? Title { get; init; }
    public string? Subtitle { get; init; }
    public IReadOnlyList<string>? Authors { get; init; }
    public string? Description { get; init; }
    public string? Publisher { get; init; }
    public DateOnly? Published { get; init; }
    public string? Language { get; init; }
    public string? Series { get; init; }
    public decimal? SeriesPosition { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
}

public static class EpubMetadataWriter
{
    private static readonly XNamespace Container = "urn:oasis:names:tc:opendocument:xmlns:container";
    private static readonly XNamespace Opf = "http://www.idpf.org/2007/opf";
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";

    public static bool Supports(string path) => string.Equals(Path.GetExtension(path), ".epub", StringComparison.OrdinalIgnoreCase);

    public static async Task<IReadOnlyList<string>> WriteAsync(string path, EpubMetadataUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(update);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var temp = Path.Combine(directory, $".{Path.GetFileName(path)}.opdsy-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            await using (var target = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await source.CopyToAsync(target, cancellationToken);
            }

            IReadOnlyList<string> written;
            var zip = await ZipFile.OpenAsync(temp, ZipArchiveMode.Update, cancellationToken);
            await using (zip)
            {
                var entry = await PackageEntryAsync(zip, cancellationToken);
                XDocument document;
                await using (var stream = await entry.OpenAsync(cancellationToken))
                {
                    document = SecureXml.Load(stream);
                }

                written = Apply(document, update);
                await using var output = await entry.OpenAsync(cancellationToken);
                output.SetLength(0);
                await using var writer = XmlWriter.Create(output, new XmlWriterSettings { Indent = true, Async = true, Encoding = new System.Text.UTF8Encoding(false) });
                await document.SaveAsync(writer, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temp, path, overwrite: true);
            return written;
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException)
        {
            throw new InvalidBookException("The EPUB could not be updated.", ex);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    internal static IReadOnlyList<string> Apply(XDocument document, EpubMetadataUpdate update)
    {
        var package = document.Root ?? throw new InvalidBookException("The EPUB package document is empty.");
        var metadata = package.Element(Opf + "metadata") ?? throw new InvalidBookException("The EPUB package has no metadata.");
        var epub3 = ((string?)package.Attribute("version"))?.StartsWith('3') == true;
        var refinements = new Refinements(metadata);
        var written = new List<string>();

        if (update.Title is { } title)
        {
            SetTitle(metadata, refinements, title);
            written.Add("title");
        }

        if (update.Subtitle is { } subtitle && epub3)
        {
            SetSubtitle(metadata, refinements, subtitle);
            written.Add("subtitle");
        }

        if (update.Authors is { Count: > 0 } authors)
        {
            SetAuthors(metadata, refinements, authors, epub3);
            written.Add("authors");
        }

        written.AddRange(SetSimple(metadata, update));

        if (update.Series is { } series)
        {
            SetSeries(metadata, series, update.SeriesPosition);
            written.Add("series");
        }

        if (update.Tags is { Count: > 0 } tags)
        {
            metadata.Elements(Dc + "subject").Remove();
            metadata.Add(tags.Select(t => new XElement(Dc + "subject", t)));
            written.Add("tags");
        }

        return written;
    }

    private static IEnumerable<string> SetSimple(XElement metadata, EpubMetadataUpdate update)
    {
        if (update.Description is { } description)
        {
            Replace(metadata, "description", description);
            yield return "description";
        }

        if (update.Publisher is { } publisher)
        {
            Replace(metadata, "publisher", publisher);
            yield return "publisher";
        }

        if (update.Published is { } published)
        {
            SetDate(metadata, published);
            yield return "published";
        }

        if (update.Language is { } language)
        {
            Replace(metadata, "language", language);
            yield return "language";
        }
    }

    private static async Task<ZipArchiveEntry> PackageEntryAsync(ZipArchive zip, CancellationToken cancellationToken)
    {
        var container = zip.GetEntry("META-INF/container.xml") ?? throw new InvalidBookException("The EPUB has no container document.");
        string? path;
        await using (var stream = await container.OpenAsync(cancellationToken))
        {
            path = (string?)SecureXml.Load(stream).Descendants(Container + "rootfile").FirstOrDefault()?.Attribute("full-path");
        }

        return (path is null ? null : zip.GetEntry(path)) ?? throw new InvalidBookException("The EPUB package document is missing.");
    }

    private static void SetTitle(XElement metadata, Refinements refinements, string title)
    {
        var titles = metadata.Elements(Dc + "title").ToList();
        var main = titles.FirstOrDefault(t => refinements.Get(t, "title-type") is null or "main") ?? titles.FirstOrDefault();
        if (main is null)
        {
            metadata.AddFirst(new XElement(Dc + "title", title));
            return;
        }

        main.Value = title;
        refinements.Remove(main, "file-as");
        metadata.Elements(Opf + "meta").Where(m => string.Equals((string?)m.Attribute("name"), "calibre:title_sort", StringComparison.OrdinalIgnoreCase)).Remove();
    }

    private static void SetSubtitle(XElement metadata, Refinements refinements, string subtitle)
    {
        var existing = metadata.Elements(Dc + "title").FirstOrDefault(t => refinements.Get(t, "title-type") == "subtitle");
        if (existing is not null)
        {
            existing.Value = subtitle;
            return;
        }

        var id = refinements.UniqueId("subtitle");
        metadata.Add(
            new XElement(Dc + "title", new XAttribute("id", id), subtitle),
            new XElement(Opf + "meta", new XAttribute("refines", "#" + id), new XAttribute("property", "title-type"), "subtitle"));
    }

    private static void SetAuthors(XElement metadata, Refinements refinements, IReadOnlyList<string> authors, bool epub3)
    {
        foreach (var creator in metadata.Elements(Dc + "creator").ToList())
        {
            var role = (string?)creator.Attribute(Opf + "role") ?? refinements.Get(creator, "role");
            if (role is null || string.Equals(role, "aut", StringComparison.OrdinalIgnoreCase))
            {
                refinements.RemoveAll(creator);
                creator.Remove();
            }
        }

        var anchor = metadata.Elements(Dc + "title").LastOrDefault();
        var added = new List<XElement>();
        foreach (var name in authors)
        {
            if (epub3)
            {
                var id = refinements.UniqueId("author");
                added.Add(new XElement(Dc + "creator", new XAttribute("id", id), name));
                added.Add(new XElement(Opf + "meta", new XAttribute("refines", "#" + id), new XAttribute("property", "role"), new XAttribute("scheme", "marc:relators"), "aut"));
            }
            else
            {
                added.Add(new XElement(Dc + "creator", new XAttribute(Opf + "role", "aut"), name));
            }
        }

        if (anchor is null)
        {
            metadata.Add(added);
        }
        else
        {
            anchor.AddAfterSelf(added);
        }
    }

    private static void Replace(XElement metadata, string name, string value)
    {
        var existing = metadata.Element(Dc + name);
        if (existing is null)
        {
            metadata.Add(new XElement(Dc + name, value));
        }
        else
        {
            existing.Value = value;
            metadata.Elements(Dc + name).Skip(1).Remove();
        }
    }

    private static void SetDate(XElement metadata, DateOnly published)
    {
        var value = published.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var dates = metadata.Elements(Dc + "date").ToList();
        var date = dates.FirstOrDefault(d => string.Equals((string?)d.Attribute(Opf + "event"), "publication", StringComparison.OrdinalIgnoreCase))
            ?? dates.FirstOrDefault(d => d.Attribute(Opf + "event") is null);
        if (date is null)
        {
            metadata.Add(new XElement(Dc + "date", value));
        }
        else
        {
            date.Value = value;
        }
    }

    private static void SetSeries(XElement metadata, string series, decimal? position)
    {
        metadata.Elements(Opf + "meta")
            .Where(m => (string?)m.Attribute("name") is { } n && (n.Equals("calibre:series", StringComparison.OrdinalIgnoreCase) || n.Equals("calibre:series_index", StringComparison.OrdinalIgnoreCase)))
            .Remove();
        metadata.Add(new XElement(Opf + "meta", new XAttribute("name", "calibre:series"), new XAttribute("content", series)));
        if (position is { } index)
        {
            metadata.Add(new XElement(Opf + "meta", new XAttribute("name", "calibre:series_index"), new XAttribute("content", index.ToString(CultureInfo.InvariantCulture))));
        }
    }

    private sealed class Refinements(XElement metadata)
    {
        private readonly HashSet<string> issued = new(StringComparer.Ordinal);

        public string? Get(XElement element, string property) =>
            Find(element, property).Select(m => m.Value.Trim()).FirstOrDefault();

        public void Remove(XElement element, string property) => Find(element, property).Remove();

        public void RemoveAll(XElement element)
        {
            if ((string?)element.Attribute("id") is { } id)
            {
                metadata.Elements(Opf + "meta").Where(m => (string?)m.Attribute("refines") == "#" + id).Remove();
            }
        }

        public string UniqueId(string prefix)
        {
            var ids = metadata.Document!.Descendants().Select(e => (string?)e.Attribute("id")).Where(i => i is not null).ToHashSet(StringComparer.Ordinal);
            var n = 1;
            while (ids.Contains($"opdsy-{prefix}-{n}") || issued.Contains($"opdsy-{prefix}-{n}"))
            {
                n++;
            }

            issued.Add($"opdsy-{prefix}-{n}");
            return $"opdsy-{prefix}-{n}";
        }

        private List<XElement> Find(XElement element, string property) =>
            (string?)element.Attribute("id") is { } id
                ? [.. metadata.Elements(Opf + "meta").Where(m => (string?)m.Attribute("refines") == "#" + id && (string?)m.Attribute("property") == property)]
                : [];
    }
}
