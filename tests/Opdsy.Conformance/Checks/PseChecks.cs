using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;

namespace Opdsy.Conformance.Checks;

internal sealed class AtomFacetsCheck : ICheck
{
    private const int MaximumLinks = 40;

    public string Id => "opds12.facets";
    public string Title => "OPDS 1.2 facets carry opds:facetGroup, opds:activeFacet and thr:count matching the OPDS 2.0 facets exactly, and each count is delivered";
    public string SpecReference => "7.1.6";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (feed, start, error) = await Atom.FirstLibraryAsync(context, cancellationToken);
        if (feed is null)
        {
            return error is null ? Opds.Skip("No library has a publication.") : CheckOutcome.Fail(error);
        }

        var facets = Atom.Links(feed).Where(l => Atom.Rel(l) == Atom.FacetRel).ToList();
        var atom = facets.Select(Describe).ToList();
        if (atom.Count == 0 || atom.Any(f => f is null))
        {
            return CheckOutcome.Fail($"{start} has no facets, or a facet without a title, opds:facetGroup or thr:count.");
        }

        var (json, alternateError) = await Atom.AlternateJsonAsync(context, start!, feed, cancellationToken);
        if (json is null)
        {
            return CheckOutcome.Fail(alternateError!);
        }

        using (json)
        {
            var expected = JsonFacets(json.RootElement);
            var actual = atom.Select(f => f!.Value).Order().ToList();
            if (!expected.SequenceEqual(actual))
            {
                return CheckOutcome.Fail($"The facets of {start} differ from its OPDS 2.0 alternate: {expected.Count} in 2.0, {actual.Count} in 1.2.");
            }
        }

        foreach (var link in facets.Take(MaximumLinks))
        {
            if (await DeliveredProblemAsync(context, link, start!, cancellationToken) is { } problem)
            {
                return CheckOutcome.Fail(problem);
            }
        }

        return new CheckOutcome(CheckStatus.Passed, $"{atom.Count} facets match OPDS 2.0.");
    }

    private static (string Group, string Title, int Count, bool Active)? Describe(XElement link)
    {
        var group = (string?)link.Attribute(Atom.OpdsNs + "facetGroup");
        var title = (string?)link.Attribute("title");
        var count = Atom.Number(link.Attribute(Atom.ThreadNs + "count"));
        return group is null || title is null || count is null
            ? null
            : (group, title, count.Value, (string?)link.Attribute(Atom.OpdsNs + "activeFacet") == "true");
    }

    private static List<(string Group, string Title, int Count, bool Active)> JsonFacets(JsonElement feed) =>
        [.. Opds.Collection(feed, "facets")
            .SelectMany(g => Opds.Links(g).Select(l => (
                Opds.Text(g.GetProperty("metadata"), "title") ?? string.Empty,
                Opds.Text(l, "title") ?? string.Empty,
                l.TryGetProperty("properties", out var p) ? Opds.Number(p, "numberOfItems") ?? -1 : -1,
                Opds.HasRel(l, "self"))))
            .Order()];

    private static async Task<string?> DeliveredProblemAsync(CheckContext context, XElement link, Uri start, CancellationToken cancellationToken)
    {
        var uri = Atom.Href(link, start)!;
        var (_, feed, error) = await Atom.FetchAsync(context, uri, cancellationToken);
        if (feed is null)
        {
            return error;
        }

        var count = Atom.Number(link.Attribute(Atom.ThreadNs + "count"));
        var delivered = Atom.Number(feed, Atom.OpenSearchNs + "totalResults") ?? Atom.Entries(feed).Count();
        return delivered == count ? null : $"The facet {uri} claims {count} items but its feed reports {delivered}.";
    }
}

internal sealed class PseCheck : ICheck
{
    private const int MaximumComics = 20;
    private const int MaximumFeeds = 50;
    private static readonly string[] StreamTypes = ["image/jpeg", "image/png", "image/gif"];

    public string Id => "opds12.pse";
    public string Title => "Comics in OPDS 1.2 carry an OPDS-PSE 1.2 stream link whose zero-based pages are JPEG, PNG or GIF and match the DiViNa reading order";
    public string SpecReference => "7.2.2, 7.2.3, 7.2.4";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (entries, error) = await StreamEntriesAsync(context, cancellationToken);
        if (error is not null)
        {
            return CheckOutcome.Fail(error);
        }

        if (entries.Count == 0)
        {
            return Opds.Skip("No OPDS 1.2 entry has a PSE stream link.");
        }

        var transcoded = 0;
        foreach (var (entry, baseUri) in entries.Take(MaximumComics))
        {
            var (converted, problem) = await EntryProblemAsync(context, entry, baseUri, cancellationToken);
            if (problem is not null)
            {
                return CheckOutcome.Fail(problem);
            }

            transcoded += converted ? 1 : 0;
        }

        return new CheckOutcome(CheckStatus.Passed, $"{Math.Min(entries.Count, MaximumComics)} comics stream, {transcoded} transcoded to a PSE image type.");
    }

    private static async Task<(List<(XElement Entry, Uri BaseUri)> Entries, string? Error)> StreamEntriesAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var librariesUri = new Uri(context.BaseUrl, "opds/v1.2/libraries");
        var (_, libraries, error) = await Atom.FetchAsync(context, librariesUri, cancellationToken);
        if (libraries is null)
        {
            return ([], error);
        }

        var found = new List<(XElement, Uri)>();
        var queue = new Queue<Uri>(Atom.Entries(libraries).Select(e => Atom.Href(Atom.Links(e).FirstOrDefault(), librariesUri)).OfType<Uri>());
        for (var fetched = 0; queue.Count > 0 && fetched < MaximumFeeds; fetched++)
        {
            var uri = queue.Dequeue();
            var (_, feed, feedError) = await Atom.FetchAsync(context, uri, cancellationToken);
            if (feed is null)
            {
                return ([], feedError);
            }

            found.AddRange(Atom.Entries(feed).Where(e => Atom.Link(e, Atom.PseStreamRel) is not null).Select(e => (e, uri)));
            if (Atom.Href(Atom.Link(feed, "next"), uri) is { } next)
            {
                queue.Enqueue(next);
            }
        }

        return (found, null);
    }

    private static async Task<(bool Transcoded, string? Problem)> EntryProblemAsync(CheckContext context, XElement entry, Uri baseUri, CancellationToken cancellationToken)
    {
        var link = Atom.Link(entry, Atom.PseStreamRel)!;
        var template = (string?)link.Attribute("href") ?? string.Empty;
        var count = Atom.Number(link.Attribute(Atom.PseNs + "count"));
        if (count is null or 0 || !template.Contains("{pageNumber}", StringComparison.Ordinal) || !template.Contains("{maxWidth}", StringComparison.Ordinal)
            || !StreamTypes.Contains(Atom.Type(link)) || LastReadProblem(link, count.Value) is not null)
        {
            return (false, $"The PSE link {template} lacks a positive pse:count, {{pageNumber}}, {{maxWidth}}, an image type or a valid pse:lastRead and pse:lastReadDate.");
        }

        foreach (var (page, status) in new[] { (0, HttpStatusCode.OK), (count.Value - 1, HttpStatusCode.OK), (count.Value, HttpStatusCode.NotFound) })
        {
            if (await PageProblemAsync(context, Fill(template, page, baseUri), status, cancellationToken) is { } problem)
            {
                return (false, problem);
            }
        }

        return await DivinaParityAsync(context, entry, baseUri, count.Value, cancellationToken);
    }

    private static string? LastReadProblem(XElement link, int count)
    {
        var lastRead = link.Attribute(Atom.PseNs + "lastRead");
        var lastReadDate = (string?)link.Attribute(Atom.PseNs + "lastReadDate");
        if (lastRead is null)
        {
            return lastReadDate is null ? null : "pse:lastReadDate without pse:lastRead.";
        }

        return Atom.Number(lastRead) is >= 1 and var value && value <= count
            && DateTimeOffset.TryParse(lastReadDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            ? null
            : "pse:lastRead is outside 1 to pse:count or has no pse:lastReadDate.";
    }

    private static Uri Fill(string template, int page, Uri baseUri) =>
        new(baseUri, template.Replace("{pageNumber}", page.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{maxWidth}", Divina.MaxWidthProbe.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));

    private static async Task<string?> PageProblemAsync(CheckContext context, Uri uri, HttpStatusCode expected, CancellationToken cancellationToken)
    {
        var fetched = await Opds.FetchAsync(context, uri, cancellationToken);
        if (fetched.Status != expected)
        {
            return $"{uri} returned {(int)fetched.Status}, expected {(int)expected}.";
        }

        if (expected != HttpStatusCode.OK)
        {
            return null;
        }

        return StreamTypes.Contains(fetched.MediaType) && Sniff(fetched.Body) == fetched.MediaType
            ? null
            : $"{uri} returned {fetched.MediaType} with a body that is not that type; PSE pages must be JPEG, PNG or GIF.";
    }

    private static string? Sniff(byte[] body) => body switch
    {
        [0xFF, 0xD8, ..] => "image/jpeg",
        [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
        [0x47, 0x49, 0x46, 0x38, ..] => "image/gif",
        _ => null,
    };

    private static async Task<(bool Transcoded, string? Problem)> DivinaParityAsync(CheckContext context, XElement entry, Uri baseUri, int count, CancellationToken cancellationToken)
    {
        var (publication, error) = await Atom.AlternateJsonAsync(context, Atom.Href(Atom.Link(entry, "alternate", Atom.MediaType), baseUri) ?? baseUri, await StandaloneAsync(context, entry, baseUri, cancellationToken), cancellationToken);
        if (publication is null)
        {
            return (false, error);
        }

        Uri? manifestUri;
        using (publication)
        {
            manifestUri = Opds.Links(publication.RootElement).Where(Divina.IsManifestLink).Select(l => Opds.Resolve(baseUri, l)).FirstOrDefault();
        }

        if (manifestUri is null)
        {
            return (false, $"A comic with a PSE link in {baseUri} has no DiViNa manifest in OPDS 2.0.");
        }

        var (manifest, manifestError) = await Divina.FetchAsync(context, manifestUri, cancellationToken);
        if (manifest is null)
        {
            return (false, manifestError);
        }

        using (manifest)
        {
            var order = Divina.ReadingOrder(manifest);
            return order.Count == count
                ? (order.Any(p => !StreamTypes.Contains(Opds.Text(p, "type"))), null)
                : (false, $"{manifestUri} lists {order.Count} pages but pse:count is {count}.");
        }
    }

    private static async Task<XElement> StandaloneAsync(CheckContext context, XElement entry, Uri baseUri, CancellationToken cancellationToken)
    {
        var self = Atom.Href(Atom.Link(entry, "alternate", Atom.MediaType), baseUri);
        if (self is null)
        {
            return entry;
        }

        var (_, document, _) = await Atom.FetchAsync(context, self, cancellationToken);
        return document ?? entry;
    }
}
