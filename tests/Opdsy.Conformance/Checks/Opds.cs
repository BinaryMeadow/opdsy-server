using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Opdsy.Conformance.Checks;

internal static class Opds
{
    public const string FeedType = "application/opds+json";
    public const string PublicationType = "application/opds-publication+json";
    public const string ProblemType = "application/problem+json";
    public const string OpenAccess = "http://opds-spec.org/acquisition/open-access";

    public static readonly Uri FeedSchema = new("https://specs.opds.io/schema/feed.schema.json");
    public static readonly Uri PublicationSchema = new("https://specs.opds.io/schema/publication.schema.json");

    public static Uri Root(CheckContext context) => new(context.BaseUrl, "opds/v2");

    public static async Task<Fetched> FetchAsync(CheckContext context, Uri uri, CancellationToken cancellationToken, Action<HttpRequestMessage>? configure = null, HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, uri);
        configure?.Invoke(request);
        using var response = await context.Http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return new Fetched(uri, response.StatusCode, response.Headers, response.Content.Headers, body);
    }

    public static async Task<(Fetched Response, JsonDocument? Document, string? Error)> FetchJsonAsync(CheckContext context, Uri uri, string mediaType, CancellationToken cancellationToken)
    {
        var fetched = await FetchAsync(context, uri, cancellationToken, r => r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(mediaType)));
        if (fetched.Status != HttpStatusCode.OK)
        {
            return (fetched, null, $"{uri} returned {(int)fetched.Status}.");
        }

        if (!string.Equals(fetched.MediaType, mediaType, StringComparison.OrdinalIgnoreCase))
        {
            return (fetched, null, $"{uri} has Content-Type {fetched.MediaType}, expected {mediaType}.");
        }

        var schema = await context.Schemas.LoadAsync(SchemaFor(mediaType)!, cancellationToken);
        var errors = schema.Validate(fetched.Text);
        if (errors.Count > 0)
        {
            return (fetched, null, $"{uri} is not a valid {mediaType} document: " + string.Join("; ", errors.Take(5).Select(e => $"{e.Path} {e.Kind}")));
        }

        return (fetched, JsonDocument.Parse(fetched.Body), null);
    }

    public static Uri? SchemaFor(string? mediaType) => mediaType switch
    {
        FeedType => FeedSchema,
        PublicationType => PublicationSchema,
        _ => null,
    };

    public static IEnumerable<JsonElement> Links(JsonElement owner) =>
        owner.TryGetProperty("links", out var links) && links.ValueKind == JsonValueKind.Array ? links.EnumerateArray() : [];

    public static IEnumerable<JsonElement> Collection(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var items) && items.ValueKind == JsonValueKind.Array ? items.EnumerateArray() : [];

    public static bool HasRel(JsonElement link, string rel)
    {
        if (!link.TryGetProperty("rel", out var value))
        {
            return false;
        }

        return value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Any(r => string.Equals(r.GetString(), rel, StringComparison.Ordinal))
            : string.Equals(value.GetString(), rel, StringComparison.Ordinal);
    }

    public static Uri? Href(JsonElement owner, string rel, Uri baseUri)
    {
        var link = Links(owner).FirstOrDefault(l => HasRel(l, rel));
        return link.ValueKind == JsonValueKind.Object ? Resolve(baseUri, link) : null;
    }

    public static Uri? Resolve(Uri baseUri, JsonElement link) =>
        link.TryGetProperty("href", out var href) && href.GetString() is { } value && Uri.TryCreate(baseUri, value, out var uri) ? uri : null;

    public static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static int? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;

    public static async Task<(JsonDocument? Publication, Uri? Self, string? Error)> FirstPublicationAsync(CheckContext context, Func<JsonElement, bool> predicate, CancellationToken cancellationToken)
    {
        var (_, libraries, error) = await FetchJsonAsync(context, new Uri(context.BaseUrl, "opds/v2/libraries"), FeedType, cancellationToken);
        if (libraries is null)
        {
            return (null, null, error);
        }

        using (libraries)
        {
            foreach (var entry in Collection(libraries.RootElement, "navigation").ToList())
            {
                var uri = Resolve(context.BaseUrl, entry);
                while (uri is not null)
                {
                    var (_, page, pageError) = await FetchJsonAsync(context, uri, FeedType, cancellationToken);
                    if (page is null)
                    {
                        return (null, null, pageError);
                    }

                    using (page)
                    {
                        var match = Collection(page.RootElement, "publications").FirstOrDefault(predicate);
                        if (match.ValueKind == JsonValueKind.Object && Href(match, "self", uri) is { } self)
                        {
                            var (_, document, documentError) = await FetchJsonAsync(context, self, PublicationType, cancellationToken);
                            return (document, self, documentError);
                        }

                        uri = Href(page.RootElement, "next", uri);
                    }
                }
            }
        }

        return (null, null, null);
    }

    public static JsonElement? OpenAccessLink(JsonElement publication) =>
        Links(publication).Where(l => HasRel(l, OpenAccess) && IsAvailable(l)).Select(l => (JsonElement?)l).FirstOrDefault();

    public static bool IsAvailable(JsonElement link) =>
        !(link.TryGetProperty("properties", out var properties)
            && properties.TryGetProperty("availability", out var availability)
            && string.Equals(Text(availability, "state"), "unavailable", StringComparison.Ordinal));

    public static CheckOutcome Skip(string detail) => new(CheckStatus.Skipped, detail);
}

internal sealed record Fetched(Uri Uri, HttpStatusCode Status, HttpResponseHeaders Headers, HttpContentHeaders ContentHeaders, byte[] Body)
{
    public string? MediaType => ContentHeaders.ContentType?.MediaType;

    public string Text => System.Text.Encoding.UTF8.GetString(Body);

    public bool VariesOnAccept => Headers.Vary.Any(v => string.Equals(v, "Accept", StringComparison.OrdinalIgnoreCase) || v == "*");

    public string? CachingProblem()
    {
        var cache = Headers.CacheControl;
        if (cache is null)
        {
            return $"{Uri} has no Cache-Control header.";
        }

        if (cache.NoStore)
        {
            return $"{Uri} has Cache-Control: no-store.";
        }

        if (Headers.ETag is null || ContentHeaders.LastModified is null)
        {
            return $"{Uri} lacks ETag or Last-Modified.";
        }

        return null;
    }
}
