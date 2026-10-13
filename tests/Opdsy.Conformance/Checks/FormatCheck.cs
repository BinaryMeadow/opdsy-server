using System.Text.Json;

namespace Opdsy.Conformance.Checks;

internal sealed class FormatCheck : ICheck
{
    private static readonly HashSet<string> Paged = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "application/vnd.comicbook+zip",
        "application/vnd.comicbook-rar",
        "application/x-cb7",
        "application/x-cbt",
    };

    public string Id => "opds2.formats";
    public string Title => "One publication of every served media type validates and carries the metadata its format implies";
    public string SpecReference => "7.1.7, 7.1.9, 9.2";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (found, error) = await CollectAsync(context, cancellationToken);
        if (error is not null)
        {
            return CheckOutcome.Fail(error);
        }

        var missing = context.RequiredMediaTypes.Where(t => !found.ContainsKey(t)).ToList();
        if (missing.Count > 0)
        {
            return CheckOutcome.Fail("No publication is served as " + string.Join(", ", missing) + ".");
        }

        if (found.Count == 0)
        {
            return Opds.Skip("The catalogue has no publications.");
        }

        foreach (var (mediaType, self) in found)
        {
            if (await InspectAsync(context, mediaType, self, cancellationToken) is { } problem)
            {
                return CheckOutcome.Fail(problem);
            }
        }

        return new CheckOutcome(CheckStatus.Passed, $"{found.Count} media types validated: {string.Join(", ", found.Keys.Order(StringComparer.Ordinal))}.");
    }

    private static async Task<(SortedDictionary<string, Uri> Found, string? Error)> CollectAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var found = new SortedDictionary<string, Uri>(StringComparer.OrdinalIgnoreCase);
        var (_, libraries, error) = await Opds.FetchJsonAsync(context, new Uri(context.BaseUrl, "opds/v2/libraries"), Opds.FeedType, cancellationToken);
        if (libraries is null)
        {
            return (found, error);
        }

        using (libraries)
        {
            foreach (var entry in Opds.Collection(libraries.RootElement, "navigation").ToList())
            {
                if (await WalkAsync(context, Opds.Resolve(context.BaseUrl, entry), found, cancellationToken) is { } problem)
                {
                    return (found, problem);
                }
            }
        }

        return (found, null);
    }

    private static async Task<string?> WalkAsync(CheckContext context, Uri? uri, SortedDictionary<string, Uri> found, CancellationToken cancellationToken)
    {
        for (var pages = 0; uri is not null && pages < 200; pages++)
        {
            var (_, page, error) = await Opds.FetchJsonAsync(context, uri, Opds.FeedType, cancellationToken);
            if (page is null)
            {
                return error;
            }

            using (page)
            {
                foreach (var publication in Opds.Collection(page.RootElement, "publications"))
                {
                    Record(publication, uri, found);
                }

                uri = Opds.Href(page.RootElement, "next", uri);
            }
        }

        return null;
    }

    private static void Record(JsonElement publication, Uri baseUri, SortedDictionary<string, Uri> found)
    {
        if (Opds.Href(publication, "self", baseUri) is not { } self)
        {
            return;
        }

        foreach (var link in Opds.Links(publication).Where(IsAcquisition))
        {
            if (Opds.Text(link, "type") is { } type)
            {
                found.TryAdd(type, self);
            }
        }
    }

    private static async Task<string?> InspectAsync(CheckContext context, string mediaType, Uri self, CancellationToken cancellationToken)
    {
        var (_, document, error) = await Opds.FetchJsonAsync(context, self, Opds.PublicationType, cancellationToken);
        if (document is null)
        {
            return error;
        }

        using (document)
        {
            var metadata = document.RootElement.GetProperty("metadata");
            if (Paged.Contains(mediaType) && !(Opds.Number(metadata, "numberOfPages") > 0))
            {
                return $"{self} is served as {mediaType} but has no numberOfPages.";
            }

            if ((mediaType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) || string.Equals(mediaType, Audiobooks.PackageType, StringComparison.OrdinalIgnoreCase)) && !IsAudiobook(metadata))
            {
                return $"{self} is served as {mediaType} but is not typed as an audiobook with a duration.";
            }

            return null;
        }
    }

    private static bool IsAcquisition(JsonElement link) =>
        link.TryGetProperty("rel", out var rel) && rel.ValueKind == JsonValueKind.String
        && rel.GetString()!.StartsWith("http://opds-spec.org/acquisition", StringComparison.Ordinal)
        && rel.GetString() != "http://opds-spec.org/acquisition/sample";

    private static bool IsAudiobook(JsonElement metadata) =>
        string.Equals(Opds.Text(metadata, "@type"), "http://schema.org/Audiobook", StringComparison.Ordinal)
        && metadata.TryGetProperty("duration", out var duration)
        && duration.ValueKind == JsonValueKind.Number
        && duration.GetDouble() > 0;
}
