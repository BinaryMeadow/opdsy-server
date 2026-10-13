using System.Net;
using System.Xml.Linq;

namespace Opdsy.Conformance.Checks;

internal sealed class AtomCrawlCheck : ICheck
{
    private const int MaxRequests = 2000;
    private const string ProgressionType = "application/opds-progression+json";

    public string Id => "opds12.crawl";
    public string Title => "Every OPDS 1.2 document reachable from the 1.2 root is OPDS Atom of the right kind, links its OPDS 2.0 equivalent and back, and every publication entry links progression";
    public string SpecReference => "7.1.1, 7.1.13, 7.1.15, 7.4.2";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var root = Atom.Root(context);
        if (await RootProblemAsync(context, root, cancellationToken) is { } rootProblem)
        {
            return CheckOutcome.Fail(rootProblem);
        }

        var state = new CrawlState(root);
        while (state.Queue.Count > 0 && state.Requests < MaxRequests)
        {
            var (uri, type) = state.Queue.Dequeue();
            state.Requests++;
            var problem = IsAtom(type)
                ? await VisitAsync(context, state, uri, type!, cancellationToken)
                : await HeadAsync(context, uri, cancellationToken);
            if (problem is not null)
            {
                return CheckOutcome.Fail(problem);
            }
        }

        var detail = $"{state.Requests} requests, {state.Documents} Atom documents with alternates both ways, {state.Publications} publication entries link progression" + (state.Queue.Count > 0 ? $", stopped at the {MaxRequests} request limit" : string.Empty) + ".";
        return new CheckOutcome(CheckStatus.Passed, detail);
    }

    private static bool IsAtom(string? type) => type?.StartsWith(Atom.MediaType, StringComparison.OrdinalIgnoreCase) ?? false;

    private static async Task<string?> RootProblemAsync(CheckContext context, Uri root, CancellationToken cancellationToken)
    {
        var (_, feed, error) = await Atom.FetchAsync(context, root, cancellationToken);
        if (feed is null)
        {
            return error;
        }

        if (Atom.Link(feed, Atom.AuthDocumentRel, "application/opds-authentication+json") is null || Atom.Link(feed, "start") is null)
        {
            return $"{root} lacks a start link or a link to the authentication document.";
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, root);
        request.Headers.Accept.ParseAdd(Atom.Accept);
        using var anonymous = await context.Anonymous.SendAsync(request, cancellationToken);
        return anonymous.StatusCode == HttpStatusCode.Unauthorized && anonymous.Headers.WwwAuthenticate.Any(h => h.Scheme == "Basic")
            ? null
            : $"An anonymous request for {root} returned {(int)anonymous.StatusCode} without a Basic challenge.";
    }

    private static async Task<string?> HeadAsync(CheckContext context, Uri uri, CancellationToken cancellationToken)
    {
        var head = await Opds.FetchAsync(context, uri, cancellationToken, method: HttpMethod.Head);
        return (int)head.Status >= 400 ? $"{uri} returned {(int)head.Status}." : null;
    }

    private static async Task<string?> VisitAsync(CheckContext context, CrawlState state, Uri uri, string type, CancellationToken cancellationToken)
    {
        var (fetched, document, error) = await Atom.FetchAsync(context, uri, cancellationToken);
        if (document is null)
        {
            return error;
        }

        var declared = type.Split(';').Select(p => p.Trim()).FirstOrDefault(p => p.StartsWith("kind=", StringComparison.OrdinalIgnoreCase))?[5..];
        if (declared is not null && !string.Equals(declared, Atom.Kind(fetched), StringComparison.OrdinalIgnoreCase))
        {
            return $"{uri} was linked as kind={declared} but served as kind={Atom.Kind(fetched)}.";
        }

        var (json, alternateError) = await Atom.AlternateJsonAsync(context, uri, document, cancellationToken);
        if (json is null)
        {
            return alternateError;
        }

        json.Dispose();
        state.Documents++;
        var entries = document.Name == Atom.Ns + "entry" ? [document] : Atom.Entries(document).ToList();
        foreach (var entry in entries.Where(e => Atom.Links(e).Any(l => Atom.Rel(l)!.StartsWith("http://opds-spec.org/acquisition", StringComparison.Ordinal))))
        {
            state.Publications++;
            if (Atom.Link(entry, Atom.ProgressionRel, ProgressionType) is null)
            {
                return $"An entry in {uri} has no progression link typed {ProgressionType}.";
            }
        }

        state.Enqueue(entries.Prepend(document).SelectMany(Atom.Links), uri);
        return null;
    }

    private sealed class CrawlState(Uri root)
    {
        private readonly HashSet<string> seen = new(StringComparer.Ordinal) { root.AbsoluteUri };

        public Queue<(Uri Uri, string? Type)> Queue { get; } = new([(root, "application/atom+xml;profile=opds-catalog;kind=navigation")]);

        public int Requests { get; set; }

        public int Documents { get; set; }

        public int Publications { get; set; }

        public void Enqueue(IEnumerable<XElement> links, Uri baseUri)
        {
            foreach (var link in links)
            {
                var href = (string?)link.Attribute("href");
                var type = Atom.Type(link);
                if (href is null || href.Contains('{', StringComparison.Ordinal) || Atom.Rel(link) == Atom.FacetRel
                    || type is Opds.FeedType or Opds.PublicationType || !Uri.TryCreate(baseUri, href, out var uri)
                    || uri.Scheme is not ("http" or "https") || !string.Equals(uri.Authority, root.Authority, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var target = new Uri(uri.GetLeftPart(UriPartial.Query));
                if (seen.Add(target.AbsoluteUri))
                {
                    Queue.Enqueue((target, type));
                }
            }
        }
    }
}

internal sealed class AtomPaginationCheck : ICheck
{
    public string Id => "opds12.pagination";
    public string Title => "OPDS 1.2 acquisition feeds page with first, previous, next and last links and OpenSearch totals that match OPDS 2.0";
    public string SpecReference => "7.1.4";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (feed, start, error) = await Atom.FirstLibraryAsync(context, cancellationToken);
        if (feed is null)
        {
            return error is null ? Opds.Skip("No library has a publication.") : CheckOutcome.Fail(error);
        }

        var next = Atom.Href(Atom.Link(feed, "next"), start!);
        if (next is null)
        {
            return Opds.Skip($"{start} has a single page.");
        }

        if (Totals(feed, start!) is not var (total, size, first) || first != 1 || Atom.Link(feed, "previous") is not null)
        {
            return CheckOutcome.Fail($"{start} lacks OpenSearch totals, starts at an index other than 1 or has a previous link on page 1.");
        }

        return await LinksProblemAsync(context, feed, start!, total, size, cancellationToken) is { } problem
            ? CheckOutcome.Fail(problem)
            : CheckOutcome.Pass();
    }

    private static (int Total, int Size, int Start)? Totals(XElement feed, Uri uri)
    {
        var total = Atom.Number(feed, Atom.OpenSearchNs + "totalResults");
        var size = Atom.Number(feed, Atom.OpenSearchNs + "itemsPerPage");
        var start = Atom.Number(feed, Atom.OpenSearchNs + "startIndex");
        return total is null || size is null or 0 || start is null || Atom.Href(Atom.Link(feed, "first"), uri) is null || Atom.Href(Atom.Link(feed, "last"), uri) is null
            ? null
            : (total.Value, size.Value, start.Value);
    }

    private static async Task<string?> LinksProblemAsync(CheckContext context, XElement feed, Uri start, int total, int size, CancellationToken cancellationToken)
    {
        if (Atom.Entries(feed).Count() != Math.Min(total, size))
        {
            return $"{start} has {Atom.Entries(feed).Count()} entries, expected {Math.Min(total, size)}.";
        }

        var (json, error) = await Atom.AlternateJsonAsync(context, start, feed, cancellationToken);
        if (json is null)
        {
            return error;
        }

        using (json)
        {
            var metadata = json.RootElement.GetProperty("metadata");
            if (Opds.Number(metadata, "numberOfItems") != total || Opds.Number(metadata, "itemsPerPage") != size)
            {
                return $"{start} reports {total} results of {size} per page, which differs from its OPDS 2.0 alternate.";
            }
        }

        var nextUri = Atom.Href(Atom.Link(feed, "next"), start)!;
        var (_, next, nextError) = await Atom.FetchAsync(context, nextUri, cancellationToken);
        if (next is null)
        {
            return nextError;
        }

        if (Totals(next, nextUri) is not var (_, _, index) || index != size + 1 || Atom.Href(Atom.Link(next, "previous"), nextUri) is null)
        {
            return $"{nextUri} lacks a previous link or OpenSearch totals with startIndex {size + 1}.";
        }

        return await LastPageProblemAsync(context, Atom.Href(Atom.Link(feed, "last"), start)!, total, size, cancellationToken);
    }

    private static async Task<string?> LastPageProblemAsync(CheckContext context, Uri lastUri, int total, int size, CancellationToken cancellationToken)
    {
        var (_, last, error) = await Atom.FetchAsync(context, lastUri, cancellationToken);
        if (last is null)
        {
            return error;
        }

        var expectedStart = ((total - 1) / size * size) + 1;
        return Atom.Link(last, "next") is null && Atom.Number(last, Atom.OpenSearchNs + "startIndex") == expectedStart && Atom.Entries(last).Count() == total - expectedStart + 1
            ? null
            : $"{lastUri} has a next link, or does not start at {expectedStart} with {total - expectedStart + 1} entries.";
    }
}

internal sealed class OpenSearchCheck : ICheck
{
    public string Id => "opds12.opensearch";
    public string Title => "The OPDS 1.2 root links an OpenSearch 1.1 description served as application/opensearchdescription+xml whose Atom template returns results that match OPDS 2.0";
    public string SpecReference => "7.1.5";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var root = Atom.Root(context);
        var (_, feed, error) = await Atom.FetchAsync(context, root, cancellationToken);
        if (feed is null)
        {
            return CheckOutcome.Fail(error!);
        }

        var description = Atom.Href(Atom.Link(feed, "search", Atom.OpenSearchType), root);
        if (description is null)
        {
            return CheckOutcome.Fail($"{root} has no search link typed {Atom.OpenSearchType}.");
        }

        foreach (var method in new[] { HttpMethod.Head, HttpMethod.Get })
        {
            var fetched = await Opds.FetchAsync(context, description, cancellationToken, method: method);
            if (fetched.Status != HttpStatusCode.OK || !string.Equals(fetched.MediaType, Atom.OpenSearchType, StringComparison.Ordinal))
            {
                return CheckOutcome.Fail($"{method} {description} returned {(int)fetched.Status} with Content-Type {fetched.MediaType}, expected {Atom.OpenSearchType}.");
            }

            if (method == HttpMethod.Get)
            {
                return await TemplateProblemAsync(context, fetched, cancellationToken) is { } problem ? CheckOutcome.Fail(problem) : CheckOutcome.Pass();
            }
        }

        return CheckOutcome.Pass();
    }

    private static async Task<string?> TemplateProblemAsync(CheckContext context, Fetched description, CancellationToken cancellationToken)
    {
        var document = XDocument.Parse(description.Text).Root!;
        var shortName = (string?)document.Element(Atom.OpenSearchNs + "ShortName");
        var template = document.Elements(Atom.OpenSearchNs + "Url")
            .Where(u => ((string?)u.Attribute("type"))?.StartsWith(Atom.MediaType, StringComparison.OrdinalIgnoreCase) ?? false)
            .Select(u => (string?)u.Attribute("template"))
            .FirstOrDefault(t => t?.Contains("{searchTerms}", StringComparison.Ordinal) ?? false);
        if (document.Name != Atom.OpenSearchNs + "OpenSearchDescription" || string.IsNullOrWhiteSpace(shortName) || shortName.Length > 16 || template is null)
        {
            return $"{description.Uri} is not an OpenSearch 1.1 description with a ShortName of at most 16 characters and an Atom Url template using {{searchTerms}}.";
        }

        var (library, _, error) = await Atom.FirstLibraryAsync(context, cancellationToken);
        var term = library is null ? null : Atom.Entries(library).Select(e => (string?)e.Element(Atom.Ns + "title")).FirstOrDefault();
        if (term is null)
        {
            return error;
        }

        var filled = System.Text.RegularExpressions.Regex.Replace(template.Replace("{searchTerms}", Uri.EscapeDataString(term), StringComparison.Ordinal), @"\{[^}]*\?\}", string.Empty);
        var results = new Uri(description.Uri, filled);
        return await ResultsProblemAsync(context, results, cancellationToken);
    }

    private static async Task<string?> ResultsProblemAsync(CheckContext context, Uri results, CancellationToken cancellationToken)
    {
        var (fetched, feed, error) = await Atom.FetchAsync(context, results, cancellationToken);
        if (feed is null)
        {
            return error;
        }

        var total = Atom.Number(feed, Atom.OpenSearchNs + "totalResults");
        if (Atom.Kind(fetched) != "acquisition" || total is null or 0 || !Atom.Entries(feed).Any())
        {
            return $"{results} is not an acquisition feed with results and opensearch:totalResults.";
        }

        var (json, alternateError) = await Atom.AlternateJsonAsync(context, results, feed, cancellationToken);
        if (json is null)
        {
            return alternateError;
        }

        using (json)
        {
            return Opds.Number(json.RootElement.GetProperty("metadata"), "numberOfItems") == total
                ? null
                : $"{results} reports {total} results, which differs from its OPDS 2.0 alternate.";
        }
    }
}
