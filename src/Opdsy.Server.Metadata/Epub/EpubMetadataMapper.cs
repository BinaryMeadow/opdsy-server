using System.Globalization;
using VersOne.Epub.Schema;

namespace Opdsy.Server.Metadata.Epub;

internal static class EpubMetadataMapper
{
    public static BookMetadata Map(EpubPackage package)
    {
        var source = package.Metadata;
        var refinements = Refinements.From(source.MetaItems);
        var titles = source.Titles.Where(t => !string.IsNullOrWhiteSpace(t.Title)).ToList();
        var main = titles.FirstOrDefault(t => refinements.Get(t.Id, "title-type") is null or "main") ?? titles.FirstOrDefault();
        var subtitle = titles.FirstOrDefault(t => refinements.Get(t.Id, "title-type") == "subtitle");

        return new BookMetadata
        {
            Title = Trim(main?.Title),
            SortTitle = Trim(refinements.Get(main?.Id, "file-as") ?? Meta(source, "calibre:title_sort")),
            Subtitle = Trim(subtitle?.Title),
            Contributors = [.. Contributors(source, refinements)],
            Language = Trim(source.Languages.FirstOrDefault()?.Language),
            Publisher = Trim(source.Publishers.FirstOrDefault()?.Publisher),
            Description = DescriptionSanitiser.Sanitise(Trim(source.Descriptions.FirstOrDefault()?.Description)),
            Published = PublicationDate(source),
            Identifiers = [.. Identifiers(source, refinements)],
            Subjects = [.. Subjects(source, refinements)],
            Series = CalibreSeries(source) ?? CollectionSeries(source, refinements),
            Collections = [.. Collections(source, refinements)],
            ReadingProgression = Progression(package.Spine?.PageProgressionDirection),
            Accessibility = EpubAccessibilityMapper.Map(source),
            Rating = CalibreRating(Meta(source, "calibre:rating")),
        };
    }

    private static IEnumerable<BookContributor> Contributors(EpubMetadata source, Refinements refinements)
    {
        foreach (var creator in source.Creators.Where(c => !string.IsNullOrWhiteSpace(c.Creator)))
        {
            yield return Contributor(creator.Creator, creator.Id, creator.Role, creator.FileAs, refinements, ContributorRoles.Author);
        }

        foreach (var contributor in source.Contributors.Where(c => !string.IsNullOrWhiteSpace(c.Contributor)))
        {
            yield return Contributor(contributor.Contributor, contributor.Id, contributor.Role, contributor.FileAs, refinements, ContributorRoles.Contributor);
        }
    }

    private static BookContributor Contributor(string name, string? id, string? role, string? fileAs, Refinements refinements, string fallbackRole) =>
        new(
            name.Trim(),
            ContributorRoles.FromMarcRelator(role ?? refinements.Get(id, "role"), fallbackRole),
            Trim(fileAs ?? refinements.Get(id, "file-as")));

    private static IEnumerable<BookIdentifier> Identifiers(EpubMetadata source, Refinements refinements)
    {
        foreach (var identifier in source.Identifiers.Where(i => !string.IsNullOrWhiteSpace(i.Identifier)))
        {
            var value = identifier.Identifier.Trim();
            var scheme = identifier.Scheme ?? refinements.Get(identifier.Id, "identifier-type") ?? InferScheme(value);
            yield return new BookIdentifier(value, Trim(scheme)?.ToLowerInvariant());
        }
    }

    private static string? InferScheme(string value)
    {
        if (value.StartsWith("urn:isbn:", StringComparison.OrdinalIgnoreCase))
        {
            return "isbn";
        }

        return value.StartsWith("urn:uuid:", StringComparison.OrdinalIgnoreCase) ? "uuid" : null;
    }

    private static IEnumerable<BookSubject> Subjects(EpubMetadata source, Refinements refinements) =>
        source.Subjects
            .Where(s => !string.IsNullOrWhiteSpace(s.Subject))
            .Select(s => new BookSubject(s.Subject.Trim(), Trim(refinements.Get(s.Id, "authority")), Trim(refinements.Get(s.Id, "term"))));

    private static DateOnly? PublicationDate(EpubMetadata source)
    {
        var date = source.Dates.FirstOrDefault(d => string.Equals(d.Event, "publication", StringComparison.OrdinalIgnoreCase))
            ?? source.Dates.FirstOrDefault(d => string.IsNullOrEmpty(d.Event));
        return ParseDate(date?.Date);
    }

    internal static DateOnly? ParseDate(string? value)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var full) && value.Length > 7)
        {
            return DateOnly.FromDateTime(full.UtcDateTime);
        }

        string[] formats = ["yyyy-MM", "yyyy"];
        return DateOnly.TryParseExact(value, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var partial) ? partial : null;
    }

    private static BookSeries? CalibreSeries(EpubMetadata source)
    {
        var name = Trim(Meta(source, "calibre:series"));
        return name is null ? null : new BookSeries(name, ParsePosition(Meta(source, "calibre:series_index")));
    }

    private static BookSeries? CollectionSeries(EpubMetadata source, Refinements refinements)
    {
        var collection = source.MetaItems
            .Where(m => m.Property == "belongs-to-collection" && !string.IsNullOrWhiteSpace(m.Content))
            .FirstOrDefault(m => refinements.Get(m.Id, "collection-type") is null or "series");
        return collection is null
            ? null
            : new BookSeries(collection.Content.Trim(), ParsePosition(refinements.Get(collection.Id, "group-position")));
    }

    private static IEnumerable<BookGroup> Collections(EpubMetadata source, Refinements refinements) =>
        source.MetaItems
            .Where(m => m.Property == "belongs-to-collection" && string.IsNullOrEmpty(m.Refines) && !string.IsNullOrWhiteSpace(m.Content))
            .Where(m => refinements.Get(m.Id, "collection-type") is { } type && type != "series")
            .Select(m => new BookGroup(m.Content.Trim(), CollectionKinds.Collection, ParsePosition(refinements.Get(m.Id, "group-position"))))
            .DistinctBy(c => c.Name)
            .Take(20);

    private static string? Progression(EpubPageProgressionDirection? direction) => direction switch
    {
        EpubPageProgressionDirection.LEFT_TO_RIGHT => ReadingProgressions.LeftToRight,
        EpubPageProgressionDirection.RIGHT_TO_LEFT => ReadingProgressions.RightToLeft,
        _ => null,
    };

    private static BookRating? CalibreRating(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var rating) ? BookRating.Create(rating / 2, source: "Calibre") : null;

    private static decimal? ParsePosition(string? value) =>
        decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var position) && position is >= -999_999 and <= 999_999 ? decimal.Round(position, 3) : null;

    private static string? Meta(EpubMetadata source, string name) =>
        source.MetaItems.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase))?.Content;

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed class Refinements
    {
        private readonly Dictionary<(string Id, string Property), string> values = [];

        public static Refinements From(IEnumerable<EpubMetadataMeta> items)
        {
            var result = new Refinements();
            foreach (var item in items.Where(i => !string.IsNullOrEmpty(i.Refines) && !string.IsNullOrEmpty(i.Property)))
            {
                var key = (item.Refines!.TrimStart('#'), item.Property!);
                if (!result.values.TryAdd(key, item.Content) && key.Item2 == "role" && string.Equals(item.Content, "aut", StringComparison.OrdinalIgnoreCase))
                {
                    result.values[key] = item.Content;
                }
            }

            return result;
        }

        public string? Get(string? id, string property) =>
            id is not null && values.TryGetValue((id, property), out var value) ? value : null;
    }
}
