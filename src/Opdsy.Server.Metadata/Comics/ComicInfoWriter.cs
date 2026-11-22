using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Opdsy.Server.Metadata.Comics;

public static class ComicInfoWriter
{
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";
    private static readonly XNamespace Xsd = "http://www.w3.org/2001/XMLSchema";

    private static readonly XmlSchemaOrder Order = new(
        "Title", "Series", "Number", "Count", "Volume", "AlternateSeries", "AlternateNumber", "AlternateCount", "Summary", "Notes",
        "Year", "Month", "Day", "Writer", "Penciller", "Inker", "Colorist", "Letterer", "CoverArtist", "Editor", "Translator",
        "Publisher", "Imprint", "Genre", "Tags", "Web", "PageCount", "LanguageISO", "Format", "BlackAndWhite", "Manga",
        "Characters", "Teams", "Locations", "ScanInformation", "StoryArc", "StoryArcNumber", "SeriesGroup", "AgeRating", "Pages");

    public static bool Supports(string path) => string.Equals(Path.GetExtension(path), ".cbz", StringComparison.OrdinalIgnoreCase);

    public static Task<IReadOnlyList<string>> WriteAsync(string path, BookMetadataUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(update);
        return MetadataFileWriter.ReplaceAsync(path, temp => Task.Run(() => Rewrite(path, temp, update, cancellationToken), cancellationToken), cancellationToken);
    }

    internal static IReadOnlyList<string> Apply(XElement info, BookMetadataUpdate update)
    {
        var written = new List<string>();
        void Set(string field, string element, string? value)
        {
            if (value is not null)
            {
                Order.Set(info, element, value);
                written.Add(field);
            }
        }

        Set("title", "Title", update.Title);
        Set("authors", "Writer", update.Authors is { Count: > 0 } authors ? string.Join(", ", authors) : null);
        Set("description", "Summary", MetadataFileWriter.PlainText(update.Description));
        Set("publisher", "Publisher", update.Publisher);
        Set("language", "LanguageISO", update.Language);
        if (update.Published is { } published)
        {
            Order.Set(info, "Year", published.Year.ToString(CultureInfo.InvariantCulture));
            Order.Set(info, "Month", published.Month.ToString(CultureInfo.InvariantCulture));
            Order.Set(info, "Day", published.Day.ToString(CultureInfo.InvariantCulture));
            written.Add("published");
        }

        if (update.Series is { } series)
        {
            Order.Set(info, "Series", series);
            if (update.SeriesPosition is { } position)
            {
                Order.Set(info, "Number", MetadataFileWriter.Number(position));
            }

            written.Add("series");
        }

        if (update.Tags is { Count: > 0 } tags)
        {
            Order.Set(info, "Genre", string.Join(", ", tags));
            XmlSchemaOrder.Remove(info, "Tags");
            written.Add("tags");
        }

        return written;
    }

    private static IReadOnlyList<string> Rewrite(string path, string temp, BookMetadataUpdate update, CancellationToken cancellationToken)
    {
        try
        {
            using var source = ZipFile.OpenRead(path);
            var existing = source.Entries.Where(IsComicInfo).OrderBy(e => e.FullName.Count(c => c is '/' or '\\')).FirstOrDefault();
            var document = Load(existing);
            var written = Apply(document.Root!, update);
            using (var target = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                foreach (var entry in source.Entries.Where(e => e != existing))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Copy(entry, target);
                }

                var info = target.CreateEntry(existing?.FullName ?? "ComicInfo.xml", CompressionLevel.Optimal);
                using var output = info.Open();
                using var writer = XmlWriter.Create(output, new XmlWriterSettings { Indent = true, Encoding = new System.Text.UTF8Encoding(false) });
                document.Save(writer);
            }

            return written;
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidBookException("The comic archive could not be updated.", ex);
        }
    }

    private static XDocument Load(ZipArchiveEntry? entry)
    {
        if (entry is not null)
        {
            using var stream = entry.Open();
            var document = SecureXml.Load(stream);
            if (document.Root?.Name.LocalName == "ComicInfo")
            {
                return document;
            }
        }

        return new XDocument(new XElement(
            "ComicInfo",
            new XAttribute(XNamespace.Xmlns + "xsi", Xsi),
            new XAttribute(XNamespace.Xmlns + "xsd", Xsd)));
    }

    private static void Copy(ZipArchiveEntry entry, ZipArchive target)
    {
        var level = ComicArchiveReader.IsPage(entry.FullName) ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
        var copy = target.CreateEntry(entry.FullName, level);
        copy.LastWriteTime = entry.LastWriteTime;
        if (entry.FullName.EndsWith('/'))
        {
            return;
        }

        using var input = entry.Open();
        using var output = copy.Open();
        input.CopyTo(output);
    }

    private static bool IsComicInfo(ZipArchiveEntry entry)
    {
        var key = entry.FullName.Replace('\\', '/');
        return string.Equals(key[(key.LastIndexOf('/') + 1)..], "ComicInfo.xml", StringComparison.OrdinalIgnoreCase);
    }
}
