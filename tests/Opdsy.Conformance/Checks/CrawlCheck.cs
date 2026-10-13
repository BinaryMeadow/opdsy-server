using System.Text.Json;

namespace Opdsy.Conformance.Checks;

internal sealed class CrawlCheck : ICheck
{
    private const int MaxRequests = 2000;

    public string Id => "opds2.crawl";
    public string Title => "Every link reachable from the root resolves, every OPDS document validates and every publication links progression";
    public string SpecReference => "4.1.1, 7.1, 7.4.2";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var root = Opds.Root(context);
        var queue = new Queue<(Uri Uri, string? Type)>([(root, Opds.FeedType)]);
        var seen = new HashSet<string>(StringComparer.Ordinal) { root.AbsoluteUri };
        var documents = 0;
        var publications = 0;
        var requests = 0;
        while (queue.Count > 0 && requests < MaxRequests)
        {
            var (uri, type) = queue.Dequeue();
            requests++;
            if (Opds.SchemaFor(type) is null)
            {
                var head = await Opds.FetchAsync(context, uri, cancellationToken, method: HttpMethod.Head);
                if ((int)head.Status >= 400)
                {
                    return CheckOutcome.Fail($"{uri} returned {(int)head.Status}.");
                }

                continue;
            }

            var (_, document, error) = await Opds.FetchJsonAsync(context, uri, type!, cancellationToken);
            if (document is null)
            {
                return CheckOutcome.Fail(error!);
            }

            using (document)
            {
                documents++;
                foreach (var publication in Publications(document.RootElement, type!))
                {
                    publications++;
                    if (Progression.LinkProblem(publication, uri) is { } problem)
                    {
                        return CheckOutcome.Fail(problem);
                    }
                }

                foreach (var (link, linkType) in Discover(document.RootElement, uri))
                {
                    if (string.Equals(link.Host, root.Host, StringComparison.OrdinalIgnoreCase) && link.Port == root.Port && seen.Add(link.AbsoluteUri))
                    {
                        queue.Enqueue((link, linkType));
                    }
                }
            }
        }

        var detail = $"{requests} requests, {documents} OPDS documents validated, {publications} publications link progression" + (queue.Count > 0 ? $", stopped at the {MaxRequests} request limit" : string.Empty) + ".";
        return new CheckOutcome(CheckStatus.Passed, detail);
    }

    private static IEnumerable<(Uri Uri, string? Type)> Discover(JsonElement element, Uri baseUri)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("href", out var href) && href.ValueKind == JsonValueKind.String && IsFollowable(element)
                    && Uri.TryCreate(baseUri, href.GetString(), out var uri) && uri.Scheme is "http" or "https")
                {
                    yield return (new Uri(uri.GetLeftPart(UriPartial.Query)), Opds.Text(element, "type"));
                }

                foreach (var property in element.EnumerateObject().Where(p => !p.NameEquals("facets")))
                {
                    foreach (var found in Discover(property.Value, baseUri))
                    {
                        yield return found;
                    }
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    foreach (var found in Discover(item, baseUri))
                    {
                        yield return found;
                    }
                }

                break;
            default:
                break;
        }
    }

    private static IEnumerable<JsonElement> Publications(JsonElement document, string type) =>
        type == Opds.PublicationType
            ? [document]
            : Opds.Collection(document, "publications").Concat(Opds.Collection(document, "groups").SelectMany(g => Opds.Collection(g, "publications")));

    private static bool IsFollowable(JsonElement link) =>
        !(link.TryGetProperty("templated", out var templated) && templated.ValueKind == JsonValueKind.True) && Opds.IsAvailable(link);
}
