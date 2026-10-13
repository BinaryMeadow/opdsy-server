using System.Text.Json;

namespace Opdsy.Conformance.Checks;

internal static class Catalogue
{
    public const int MaximumPages = 50;

    public static async Task<(List<JsonElement> Publications, string? Error)> PublicationsAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var found = new List<JsonElement>();
        var (_, libraries, error) = await Opds.FetchJsonAsync(context, new Uri(context.BaseUrl, "opds/v2/libraries"), Opds.FeedType, cancellationToken);
        if (libraries is null)
        {
            return (found, error);
        }

        using (libraries)
        {
            var pages = 0;
            foreach (var entry in Opds.Collection(libraries.RootElement, "navigation").ToList())
            {
                var uri = Opds.Resolve(context.BaseUrl, entry);
                while (uri is not null && pages++ < MaximumPages)
                {
                    var (_, page, pageError) = await Opds.FetchJsonAsync(context, uri, Opds.FeedType, cancellationToken);
                    if (page is null)
                    {
                        return (found, pageError);
                    }

                    using (page)
                    {
                        found.AddRange(Opds.Collection(page.RootElement, "publications").Select(p => p.Clone()));
                        uri = Opds.Href(page.RootElement, "next", uri);
                    }
                }
            }
        }

        return (found, null);
    }

    public static JsonElement Metadata(JsonElement publication) =>
        publication.TryGetProperty("metadata", out var metadata) ? metadata : default;

    public static string Title(JsonElement publication) =>
        Metadata(publication).ValueKind == JsonValueKind.Object ? Opds.Text(Metadata(publication), "title") ?? "(untitled)" : "(untitled)";
}

internal sealed class MetadataCheck : ICheck
{
    private static readonly string[] Roles =
    [
        "author", "translator", "editor", "artist", "illustrator", "letterer", "penciler", "colorist", "inker", "narrator", "contributor",
    ];

    public string Id => "opds2.metadata";
    public string Title => "Metadata is structured: contributor objects with sortAs, series with position and audiobooks with duration";
    public string SpecReference => "7.1.7";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (publications, error) = await Catalogue.PublicationsAsync(context, cancellationToken);
        if (error is not null)
        {
            return CheckOutcome.Fail(error);
        }

        if (publications.Count == 0)
        {
            return Opds.Skip("The catalogue has no publications.");
        }

        var sortAs = 0;
        var series = 0;
        foreach (var publication in publications)
        {
            var metadata = Catalogue.Metadata(publication);
            foreach (var contributor in Roles.SelectMany(r => Contributors(metadata, r)))
            {
                if (contributor.ValueKind != JsonValueKind.Object || Opds.Text(contributor, "name") is not { Length: > 0 })
                {
                    return CheckOutcome.Fail($"{Catalogue.Title(publication)} has a contributor that is not an object with a name.");
                }

                sortAs += Opds.Text(contributor, "sortAs") is { Length: > 0 } ? 1 : 0;
            }

            if (Series(metadata) is { } problem)
            {
                return CheckOutcome.Fail($"{Catalogue.Title(publication)} {problem}");
            }

            series += HasSeriesPosition(metadata) ? 1 : 0;
            if (IsAudiobookWithoutDuration(metadata))
            {
                return CheckOutcome.Fail($"{Catalogue.Title(publication)} is an audiobook without a positive duration.");
            }
        }

        if (sortAs == 0)
        {
            return CheckOutcome.Fail("No contributor in the catalogue has sortAs.");
        }

        return new CheckOutcome(CheckStatus.Passed, $"{publications.Count} publications, {sortAs} contributors with sortAs, {series} in a series with a position.");
    }

    private static List<JsonElement> Contributors(JsonElement metadata, string role)
    {
        if (!metadata.TryGetProperty(role, out var value))
        {
            return [];
        }

        return value.ValueKind == JsonValueKind.Array ? [.. value.EnumerateArray()] : [value];
    }

    private static bool HasSeriesPosition(JsonElement metadata) =>
        BelongsTo(metadata).ValueKind == JsonValueKind.Object
        && Opds.Collection(BelongsTo(metadata), "series").Any(s => s.TryGetProperty("position", out _));

    private static bool IsAudiobookWithoutDuration(JsonElement metadata) =>
        string.Equals(Opds.Text(metadata, "@type"), "http://schema.org/Audiobook", StringComparison.Ordinal)
        && !(metadata.TryGetProperty("duration", out var duration) && duration.ValueKind == JsonValueKind.Number && duration.GetDouble() > 0);

    private static JsonElement BelongsTo(JsonElement metadata) =>
        metadata.TryGetProperty("belongsTo", out var belongsTo) && belongsTo.ValueKind == JsonValueKind.Object ? belongsTo : default;

    private static string? Series(JsonElement metadata)
    {
        var belongsTo = BelongsTo(metadata);
        if (belongsTo.ValueKind != JsonValueKind.Object || !belongsTo.TryGetProperty("series", out var series))
        {
            return null;
        }

        var items = series.ValueKind == JsonValueKind.Array ? series.EnumerateArray().ToList() : [series];
        return items.TrueForAll(s => s.ValueKind == JsonValueKind.Object && Opds.Text(s, "name") is { Length: > 0 }
            && (!s.TryGetProperty("position", out var position) || position.ValueKind == JsonValueKind.Number))
            ? null
            : "has a series that is not an object with a name and a numeric position.";
    }
}

internal sealed class AccessibilityCheck : ICheck
{
    private static readonly string[] Described = ["accessMode", "feature", "hazard"];

    public string Id => "opds2.accessibility";
    public string Title => "Accessibility metadata from the source file is exposed in feeds and publication documents";
    public string SpecReference => "7.1.17";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (publication, self, error) = await Opds.FirstPublicationAsync(context, HasAccessibility, cancellationToken);
        if (publication is null)
        {
            return error is null ? Opds.Skip("No publication carries accessibility metadata.") : CheckOutcome.Fail(error);
        }

        using (publication)
        {
            if (!HasAccessibility(publication.RootElement))
            {
                return CheckOutcome.Fail($"{self} has accessibility metadata in its feed but not in its publication document.");
            }

            var accessibility = publication.RootElement.GetProperty("metadata").GetProperty("accessibility");
            var conformsTo = Strings(accessibility, "conformsTo");
            if (conformsTo.Exists(c => !Uri.TryCreate(c, UriKind.Absolute, out _)))
            {
                return CheckOutcome.Fail($"{self} has an accessibility conformsTo value that is not an absolute URI.");
            }

            var described = Described.Count(k => Strings(accessibility, k).Count > 0);
            return described > 0 || Opds.Text(accessibility, "summary") is not null
                ? new CheckOutcome(CheckStatus.Passed, $"{self} declares {string.Join(", ", accessibility.EnumerateObject().Select(p => p.Name))}.")
                : CheckOutcome.Fail($"{self} has an empty accessibility object.");
        }
    }

    private static bool HasAccessibility(JsonElement publication) =>
        publication.TryGetProperty("metadata", out var metadata)
        && metadata.TryGetProperty("accessibility", out var accessibility)
        && accessibility.ValueKind == JsonValueKind.Object;

    private static List<string> Strings(JsonElement owner, string name)
    {
        if (!owner.TryGetProperty(name, out var value))
        {
            return [];
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => [value.GetString()!],
            JsonValueKind.Array => [.. value.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!)],
            _ => [],
        };
    }
}
