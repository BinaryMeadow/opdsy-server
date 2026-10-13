using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Opdsy.Conformance.Checks;

internal sealed class RootFeedCheck : ICheck
{
    public string Id => "opds2.root.feed";
    public string Title => "The root feed is a valid OPDS 2.0 feed with self, modified and navigation";
    public string SpecReference => "7.1.1, 7.1.2, 7.1.13";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var root = Opds.Root(context);
        var (_, document, error) = await Opds.FetchJsonAsync(context, root, Opds.FeedType, cancellationToken);
        if (document is null)
        {
            return CheckOutcome.Fail(error!);
        }

        using (document)
        {
            var feed = document.RootElement;
            if (Opds.Href(feed, "self", root) is null)
            {
                return CheckOutcome.Fail("The root feed has no self link.");
            }

            if (Opds.Text(feed.GetProperty("metadata"), "modified") is null)
            {
                return CheckOutcome.Fail("The root feed has no metadata.modified.");
            }

            var navigation = Opds.Collection(feed, "navigation").ToList();
            if (navigation.Count == 0 || !navigation.Exists(n => string.Equals(Opds.Text(n, "type"), Opds.FeedType, StringComparison.Ordinal)))
            {
                return CheckOutcome.Fail("The root feed has no navigation entries pointing at OPDS feeds.");
            }

            return CheckOutcome.Pass();
        }
    }
}

internal sealed class PaginationCheck : ICheck
{
    public string Id => "opds2.pagination";
    public string Title => "Paged feeds carry first, previous, next and last links and consistent counts";
    public string SpecReference => "7.1.4";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (_, libraries, error) = await Opds.FetchJsonAsync(context, new Uri(context.BaseUrl, "opds/v2/libraries"), Opds.FeedType, cancellationToken);
        if (libraries is null)
        {
            return CheckOutcome.Fail(error!);
        }

        Uri? start;
        using (libraries)
        {
            start = Opds.Collection(libraries.RootElement, "navigation")
                .Where(n => n.TryGetProperty("properties", out var p) && Opds.Number(p, "numberOfItems") > 1)
                .Select(n => Opds.Resolve(context.BaseUrl, n))
                .FirstOrDefault();
        }

        if (start is null)
        {
            return Opds.Skip("No library has more than one publication.");
        }

        return await WalkAsync(context, start, cancellationToken);
    }

    private static async Task<CheckOutcome> WalkAsync(CheckContext context, Uri start, CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pages = new List<List<string>>();
        int? total = null;
        Uri? last = null;
        Uri? uri = start;
        Uri? previous = null;
        while (uri is not null && pages.Count < 1000)
        {
            var (_, page, error) = await Opds.FetchJsonAsync(context, uri, Opds.FeedType, cancellationToken);
            if (page is null)
            {
                return CheckOutcome.Fail(error!);
            }

            using (page)
            {
                var feed = page.RootElement;
                if (Counts(feed, uri, pages.Count + 1, out var count, out var size) is { } problem)
                {
                    return CheckOutcome.Fail(problem);
                }

                total ??= count;
                last ??= Opds.Href(feed, "last", uri);
                if (Opds.Href(feed, "first", uri) is null || last is null)
                {
                    return CheckOutcome.Fail($"{uri} lacks a first or last link.");
                }

                if ((pages.Count > 0) != (Opds.Href(feed, "previous", uri) is not null))
                {
                    return CheckOutcome.Fail($"{uri} has a previous link only when it is not the first page.");
                }

                var ids = Opds.Collection(feed, "publications").Select(p => Opds.Text(p.GetProperty("metadata"), "identifier") ?? string.Empty).ToList();
                if (ids.Count > size || ids.Exists(id => !seen.Add(id)))
                {
                    return CheckOutcome.Fail($"{uri} has more than itemsPerPage entries or repeats an earlier publication.");
                }

                pages.Add(ids);
                previous = pages.Count == 2 ? Opds.Href(feed, "previous", uri) : previous;
                uri = Opds.Href(feed, "next", uri);
            }
        }

        if (seen.Count != total)
        {
            return CheckOutcome.Fail($"Following next links found {seen.Count} publications, numberOfItems is {total}.");
        }

        return await ConfirmEndsAsync(context, pages, last!, previous, cancellationToken);
    }

    private static string? Counts(JsonElement feed, Uri uri, int expectedPage, out int count, out int size)
    {
        var metadata = feed.GetProperty("metadata");
        count = Opds.Number(metadata, "numberOfItems") ?? -1;
        size = Opds.Number(metadata, "itemsPerPage") ?? -1;
        var current = Opds.Number(metadata, "currentPage");
        if (count < 0 || size < 1 || current is null)
        {
            return $"{uri} lacks numberOfItems, itemsPerPage or currentPage.";
        }

        return current == expectedPage ? null : $"{uri} reports currentPage {current}, expected {expectedPage}.";
    }

    private static async Task<CheckOutcome> ConfirmEndsAsync(CheckContext context, List<List<string>> pages, Uri last, Uri? previous, CancellationToken cancellationToken)
    {
        if (await IdsAsync(context, last, cancellationToken) is not { } lastIds || !lastIds.SequenceEqual(pages[^1], StringComparer.Ordinal))
        {
            return CheckOutcome.Fail("The last link does not lead to the final page reached through next links.");
        }

        if (previous is not null && (await IdsAsync(context, previous, cancellationToken) is not { } firstIds || !firstIds.SequenceEqual(pages[0], StringComparer.Ordinal)))
        {
            return CheckOutcome.Fail("The previous link on page 2 does not lead back to page 1.");
        }

        return pages.Count > 1 ? CheckOutcome.Pass() : Opds.Skip("Only one page; previous and next could not be exercised.");
    }

    private static async Task<List<string>?> IdsAsync(CheckContext context, Uri uri, CancellationToken cancellationToken)
    {
        var (_, page, _) = await Opds.FetchJsonAsync(context, uri, Opds.FeedType, cancellationToken);
        using (page)
        {
            return page is null ? null : [.. Opds.Collection(page.RootElement, "publications").Select(p => Opds.Text(p.GetProperty("metadata"), "identifier") ?? string.Empty)];
        }
    }
}

internal sealed class PublicationDocumentCheck : ICheck
{
    public string Id => "opds2.publication.document";
    public string Title => "Publications are standalone documents with a cover and two sized thumbnails";
    public string SpecReference => "7.1.3, 7.1.7, 7.1.8";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (document, self, error) = await Opds.FirstPublicationAsync(context, p => Opds.Collection(p, "images").Any(), cancellationToken);
        if (document is null)
        {
            return error is null ? Opds.Skip("No publication with images was found.") : CheckOutcome.Fail(error);
        }

        using (document)
        {
            var publication = document.RootElement;
            if (Opds.Href(publication, "self", self!) is not { } link || link != self)
            {
                return CheckOutcome.Fail($"{self} does not link to itself with rel=self.");
            }

            var images = Opds.Collection(publication, "images").ToList();
            if (images.Count < 3)
            {
                return CheckOutcome.Fail($"{self} has {images.Count} images; a cover and two thumbnails are required.");
            }

            if (images.Exists(i => Opds.Text(i, "type") is null || Opds.Number(i, "width") is null || Opds.Number(i, "height") is null))
            {
                return CheckOutcome.Fail($"{self} has an image without type, width or height.");
            }

            return images.Select(i => Opds.Number(i, "width")).Distinct().Count() >= 3
                ? CheckOutcome.Pass()
                : CheckOutcome.Fail($"{self} images do not offer three distinct sizes.");
        }
    }
}

internal sealed class AcquisitionCheck : ICheck
{
    public string Id => "opds2.acquisition";
    public string Title => "Open-access links carry a media type, length and availability";
    public string SpecReference => "7.1.9, 7.1.11";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (document, self, error) = await Opds.FirstPublicationAsync(context, _ => true, cancellationToken);
        if (document is null)
        {
            return error is null ? Opds.Skip("The catalogue has no publications.") : CheckOutcome.Fail(error);
        }

        using (document)
        {
            var links = Opds.Links(document.RootElement).Where(l => Opds.HasRel(l, Opds.OpenAccess)).ToList();
            if (links.Count == 0)
            {
                return CheckOutcome.Fail($"{self} has no open-access acquisition link.");
            }

            foreach (var link in links)
            {
                if (Opds.Text(link, "type") is null || Opds.Number(link, "size") is not > 0)
                {
                    return CheckOutcome.Fail($"{self} has an acquisition link without a type or length.");
                }

                if (!link.TryGetProperty("properties", out var properties) || !properties.TryGetProperty("availability", out var availability)
                    || Opds.Text(availability, "state") is not ("available" or "unavailable"))
                {
                    return CheckOutcome.Fail($"{self} has an acquisition link without properties.availability.");
                }
            }

            return CheckOutcome.Pass();
        }
    }
}

internal sealed class DownloadRangeCheck : ICheck
{
    public string Id => "opds2.download.range";
    public string Title => "Downloads match the advertised type and length and honour Range and If-Range";
    public string SpecReference => "7.1.9, 7.1.18, 9.1.4";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (link, error) = await DownloadLinkAsync(context, cancellationToken);
        if (link is null)
        {
            return error ?? Opds.Skip("No available download was found.");
        }

        var (uri, type, size) = link.Value;
        var full = await Opds.FetchAsync(context, uri, cancellationToken);
        if (full.Status != HttpStatusCode.OK || !string.Equals(full.MediaType, type, StringComparison.OrdinalIgnoreCase) || full.Body.Length != size)
        {
            return CheckOutcome.Fail($"{uri} returned {(int)full.Status} {full.MediaType} with {full.Body.Length} bytes; the link advertises {type} with {size}.");
        }

        if (full.CachingProblem() is { } caching)
        {
            return CheckOutcome.Fail(caching);
        }

        var partial = await Opds.FetchAsync(context, uri, cancellationToken, r =>
        {
            r.Headers.Range = new RangeHeaderValue(0, 9);
            r.Headers.IfRange = new RangeConditionHeaderValue(full.Headers.ETag!);
        });
        if (partial.Status != HttpStatusCode.PartialContent || partial.Body.Length != Math.Min(10, size) || !partial.Body.SequenceEqual(full.Body.Take(partial.Body.Length)))
        {
            return CheckOutcome.Fail($"A Range request with a matching If-Range returned {(int)partial.Status} with {partial.Body.Length} bytes.");
        }

        var stale = await Opds.FetchAsync(context, uri, cancellationToken, r =>
        {
            r.Headers.Range = new RangeHeaderValue(0, 9);
            r.Headers.IfRange = new RangeConditionHeaderValue("\"opdsy-conformance-stale\"");
        });
        return stale.Status == HttpStatusCode.OK && stale.Body.Length == size
            ? CheckOutcome.Pass()
            : CheckOutcome.Fail($"A Range request with a stale If-Range returned {(int)stale.Status}, expected the whole file.");
    }

    internal static async Task<((Uri Uri, string Type, long Size)? Link, CheckOutcome? Error)> DownloadLinkAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (document, self, error) = await Opds.FirstPublicationAsync(context, p => Opds.OpenAccessLink(p) is not null, cancellationToken);
        if (document is null)
        {
            return (null, error is null ? null : CheckOutcome.Fail(error));
        }

        using (document)
        {
            if (Opds.OpenAccessLink(document.RootElement) is not { } link || Opds.Resolve(self!, link) is not { } uri)
            {
                return (null, CheckOutcome.Fail($"{self} has no available open-access link."));
            }

            return ((uri, Opds.Text(link, "type") ?? string.Empty, link.TryGetProperty("size", out var size) ? size.GetInt64() : -1), null);
        }
    }
}

internal sealed class DownloadConditionalCheck : ICheck
{
    public string Id => "opds2.download.conditional";
    public string Title => "Downloads answer If-None-Match and If-Modified-Since with 304";
    public string SpecReference => "7.1.18, 9.1.4";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (link, error) = await DownloadRangeCheck.DownloadLinkAsync(context, cancellationToken);
        return link is null
            ? error ?? Opds.Skip("No available download was found.")
            : await Conditional.CheckAsync(context, link.Value.Uri, null, cancellationToken);
    }
}

internal sealed class FeedConditionalCheck : ICheck
{
    public string Id => "opds2.feed.conditional";
    public string Title => "Feeds and publication documents carry validators and answer 304";
    public string SpecReference => "7.1.18, 9.1.4";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var outcome = await Conditional.CheckAsync(context, Opds.Root(context), Opds.FeedType, cancellationToken);
        if (outcome.Status != CheckStatus.Passed)
        {
            return outcome;
        }

        var (document, self, error) = await Opds.FirstPublicationAsync(context, _ => true, cancellationToken);
        if (document is null)
        {
            return error is null ? outcome : CheckOutcome.Fail(error);
        }

        document.Dispose();
        return await Conditional.CheckAsync(context, self!, Opds.PublicationType, cancellationToken);
    }
}

internal static class Conditional
{
    public static async Task<CheckOutcome> CheckAsync(CheckContext context, Uri uri, string? accept, CancellationToken cancellationToken)
    {
        void Accept(HttpRequestMessage r)
        {
            if (accept is not null)
            {
                r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
            }
        }

        var first = await Opds.FetchAsync(context, uri, cancellationToken, Accept);
        if (first.Status != HttpStatusCode.OK)
        {
            return CheckOutcome.Fail($"{uri} returned {(int)first.Status}.");
        }

        if (first.CachingProblem() is { } problem)
        {
            return CheckOutcome.Fail(problem);
        }

        var byTag = await Opds.FetchAsync(context, uri, cancellationToken, r =>
        {
            Accept(r);
            r.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        });
        var byDate = await Opds.FetchAsync(context, uri, cancellationToken, r =>
        {
            Accept(r);
            r.Headers.IfModifiedSince = first.ContentHeaders.LastModified;
        });
        if (byTag.Status != HttpStatusCode.NotModified || byDate.Status != HttpStatusCode.NotModified)
        {
            return CheckOutcome.Fail($"{uri} returned {(int)byTag.Status} for If-None-Match and {(int)byDate.Status} for If-Modified-Since, expected 304.");
        }

        return byTag.Body.Length == 0 ? CheckOutcome.Pass() : CheckOutcome.Fail($"{uri} sent a body with 304.");
    }
}

internal sealed class NegotiationCheck : ICheck
{
    private static readonly (string Accept, HttpStatusCode Status)[] Cases =
    [
        ("application/opds+json", HttpStatusCode.OK),
        ("*/*", HttpStatusCode.OK),
        ("application/*", HttpStatusCode.OK),
        ("text/html, application/opds+json;q=0.1", HttpStatusCode.OK),
        ("text/html", HttpStatusCode.NotAcceptable),
        ("application/opds+json;q=0, */*", HttpStatusCode.NotAcceptable),
    ];

    public string Id => "opds2.negotiation";
    public string Title => "Content negotiation honours q values and wildcards and varies on Accept";
    public string SpecReference => "7.1.14, 7.1.16";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var root = Opds.Root(context);
        foreach (var (accept, status) in Cases)
        {
            var response = await Opds.FetchAsync(context, root, cancellationToken, r => r.Headers.TryAddWithoutValidation("Accept", accept));
            if (response.Status != status)
            {
                return CheckOutcome.Fail($"Accept: {accept} returned {(int)response.Status}, expected {(int)status}.");
            }

            if (!response.VariesOnAccept)
            {
                return CheckOutcome.Fail($"Accept: {accept} response does not carry Vary: Accept.");
            }

            var expected = status == HttpStatusCode.OK ? Opds.FeedType : Opds.ProblemType;
            if (!string.Equals(response.MediaType, expected, StringComparison.OrdinalIgnoreCase))
            {
                return CheckOutcome.Fail($"Accept: {accept} returned Content-Type {response.MediaType}, expected {expected}.");
            }
        }

        return CheckOutcome.Pass();
    }
}

internal sealed class ProblemDetailsCheck : ICheck
{
    public string Id => "opds2.problem-details";
    public string Title => "Errors are RFC 9457 Problem Details";
    public string SpecReference => "7.1.16";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        (string Path, HttpStatusCode Status)[] cases =
        [
            ("opds/v2/publications/2147483647", HttpStatusCode.NotFound),
            ("opds/v2/libraries/2147483647", HttpStatusCode.NotFound),
            ("opds/v2/authors?page=0", HttpStatusCode.BadRequest),
        ];
        foreach (var (path, status) in cases)
        {
            var response = await Opds.FetchAsync(context, new Uri(context.BaseUrl, path), cancellationToken);
            if (response.Status != status || !string.Equals(response.MediaType, Opds.ProblemType, StringComparison.OrdinalIgnoreCase))
            {
                return CheckOutcome.Fail($"{path} returned {(int)response.Status} {response.MediaType}, expected {(int)status} {Opds.ProblemType}.");
            }

            using var problem = JsonDocument.Parse(response.Body);
            if (Opds.Number(problem.RootElement, "status") != (int)status || Opds.Text(problem.RootElement, "title") is null)
            {
                return CheckOutcome.Fail($"{path} problem document lacks a matching status or a title.");
            }
        }

        return CheckOutcome.Pass();
    }
}
