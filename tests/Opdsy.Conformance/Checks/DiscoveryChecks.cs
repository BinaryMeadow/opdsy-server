using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Opdsy.Conformance.Checks;

internal sealed partial class SearchCheck : ICheck
{
    private const int MaximumPages = 200;

    public string Id => "opds2.search";
    public string Title => "The templated search link expands to a valid, paginated results feed";
    public string SpecReference => "7.1.5, 7.1.4";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var root = Opds.Root(context);
        var (_, document, error) = await Opds.FetchJsonAsync(context, root, Opds.FeedType, cancellationToken);
        if (document is null)
        {
            return CheckOutcome.Fail(error!);
        }

        string? template;
        string? term;
        using (document)
        {
            var link = Opds.Links(document.RootElement).FirstOrDefault(l => Opds.HasRel(l, "search"));
            if (link.ValueKind != JsonValueKind.Object)
            {
                return CheckOutcome.Fail("The root feed has no search link.");
            }

            if (!link.TryGetProperty("templated", out var templated) || templated.ValueKind != JsonValueKind.True || !string.Equals(Opds.Text(link, "type"), Opds.FeedType, StringComparison.Ordinal))
            {
                return CheckOutcome.Fail($"The search link must be templated and typed {Opds.FeedType}.");
            }

            template = Opds.Text(link, "href");
            term = FirstWord(document.RootElement);
        }

        if (template is null || !template.Contains("query", StringComparison.Ordinal))
        {
            return CheckOutcome.Fail("The search template does not accept a query variable.");
        }

        if (term is null)
        {
            return Opds.Skip("The root feed lists no publication title to search for.");
        }

        var expanded = UriTemplate.Expand(template, new Dictionary<string, string> { ["query"] = term });
        if (!Uri.TryCreate(root, expanded, out var start))
        {
            return CheckOutcome.Fail($"The expanded search template '{expanded}' is not a valid URL.");
        }

        return await WalkAsync(context, start, cancellationToken);
    }

    internal static string? FirstWord(JsonElement feed)
    {
        var titles = Opds.Collection(feed, "groups")
            .SelectMany(g => Opds.Collection(g, "publications"))
            .Concat(Opds.Collection(feed, "publications"))
            .Select(p => p.TryGetProperty("metadata", out var m) ? Opds.Text(m, "title") : null)
            .OfType<string>();
        return titles.SelectMany(t => Word().Matches(t)).Select(m => m.Value).FirstOrDefault();
    }

    private static async Task<CheckOutcome> WalkAsync(CheckContext context, Uri start, CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int? total = null;
        Uri? uri = start;
        var pages = 0;
        while (uri is not null && pages < MaximumPages)
        {
            var (_, page, error) = await Opds.FetchJsonAsync(context, uri, Opds.FeedType, cancellationToken);
            if (page is null)
            {
                return CheckOutcome.Fail(error!);
            }

            using (page)
            {
                pages++;
                var count = Opds.Number(page.RootElement.GetProperty("metadata"), "numberOfItems");
                if (count is null || (total is not null && count != total))
                {
                    return CheckOutcome.Fail($"{uri} lacks a consistent metadata.numberOfItems.");
                }

                total = count;
                var ids = Opds.Collection(page.RootElement, "publications").Select(p => Opds.Text(p.GetProperty("metadata"), "identifier") ?? string.Empty).ToList();
                if (ids.Exists(id => !seen.Add(id)))
                {
                    return CheckOutcome.Fail($"{uri} repeats a publication from an earlier page.");
                }

                uri = Opds.Href(page.RootElement, "next", uri);
            }
        }

        if (uri is not null)
        {
            return Opds.Skip($"Stopped after {MaximumPages.ToString(CultureInfo.InvariantCulture)} pages of results.");
        }

        if (seen.Count == 0)
        {
            return CheckOutcome.Fail($"Searching for a word from a listed title found nothing at {start}.");
        }

        return seen.Count == total
            ? CheckOutcome.Pass()
            : CheckOutcome.Fail($"The search results listed {seen.Count.ToString(CultureInfo.InvariantCulture)} publications but advertised {total?.ToString(CultureInfo.InvariantCulture)}.");
    }

    [GeneratedRegex(@"\p{L}{3,}")]
    private static partial Regex Word();
}

internal sealed class FacetsCheck : ICheck
{
    private const int MaximumLinks = 40;

    public string Id => "opds2.facets";
    public string Title => "Publication feeds carry facets with counts, an active facet and links that deliver those counts";
    public string SpecReference => "7.1.6";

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
                .Where(n => n.TryGetProperty("properties", out var p) && Opds.Number(p, "numberOfItems") > 0)
                .Select(n => Opds.Resolve(context.BaseUrl, n))
                .FirstOrDefault();
        }

        if (start is null)
        {
            return Opds.Skip("No library has a publication.");
        }

        var (_, feed, feedError) = await Opds.FetchJsonAsync(context, start, Opds.FeedType, cancellationToken);
        if (feed is null)
        {
            return CheckOutcome.Fail(feedError!);
        }

        List<(string Group, Uri Href, int Count)> targets;
        using (feed)
        {
            if (Structure(feed.RootElement, start, out targets) is { } problem)
            {
                return CheckOutcome.Fail(problem);
            }
        }

        foreach (var (group, href, count) in targets.Take(MaximumLinks))
        {
            if (await FollowAsync(context, group, href, count, cancellationToken) is { } problem)
            {
                return CheckOutcome.Fail(problem);
            }
        }

        return CheckOutcome.Pass();
    }

    internal static string? Structure(JsonElement feed, Uri baseUri, out List<(string Group, Uri Href, int Count)> targets)
    {
        targets = [];
        var groups = Opds.Collection(feed, "facets").ToList();
        if (groups.Count == 0)
        {
            return $"{baseUri} has no facets.";
        }

        foreach (var group in groups)
        {
            var title = group.TryGetProperty("metadata", out var metadata) ? Opds.Text(metadata, "title") : null;
            var links = Opds.Links(group).ToList();
            if (title is null || links.Count == 0)
            {
                return $"A facet group in {baseUri} lacks a title or links.";
            }

            if (links.Count(l => Opds.HasRel(l, "self")) != 1)
            {
                return $"The '{title}' facet group in {baseUri} must mark exactly one active facet with rel self.";
            }

            foreach (var link in links)
            {
                var count = link.TryGetProperty("properties", out var properties) ? Opds.Number(properties, "numberOfItems") : null;
                if (count is null || Opds.Resolve(baseUri, link) is not { } href || !string.Equals(Opds.Text(link, "type"), Opds.FeedType, StringComparison.Ordinal))
                {
                    return $"A link in the '{title}' facet group in {baseUri} lacks an href, the feed type or properties.numberOfItems.";
                }

                if (!Opds.HasRel(link, "self") && count > 0)
                {
                    targets.Add((title, href, count.Value));
                }
            }
        }

        return null;
    }

    private static async Task<string?> FollowAsync(CheckContext context, string group, Uri href, int count, CancellationToken cancellationToken)
    {
        var (_, followed, error) = await Opds.FetchJsonAsync(context, href, Opds.FeedType, cancellationToken);
        if (followed is null)
        {
            return error;
        }

        using (followed)
        {
            var actual = Opds.Number(followed.RootElement.GetProperty("metadata"), "numberOfItems");
            if (actual != count)
            {
                return $"The '{group}' facet {href} advertised {count.ToString(CultureInfo.InvariantCulture)} items but the feed reports {actual?.ToString(CultureInfo.InvariantCulture) ?? "none"}.";
            }

            var active = Opds.Collection(followed.RootElement, "facets")
                .Where(g => g.TryGetProperty("metadata", out var m) && string.Equals(Opds.Text(m, "title"), group, StringComparison.Ordinal))
                .SelectMany(Opds.Links)
                .Where(l => Opds.HasRel(l, "self"))
                .Select(l => Opds.Resolve(href, l))
                .FirstOrDefault();
            return active == href ? null : $"Following the '{group}' facet {href} does not mark it as active.";
        }
    }
}

internal sealed class GroupsCheck : ICheck
{
    public string Id => "opds2.groups";
    public string Title => "Root feed groups are valid shelves whose links lead to full feeds";
    public string SpecReference => "7.1.2";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var root = Opds.Root(context);
        var (_, document, error) = await Opds.FetchJsonAsync(context, root, Opds.FeedType, cancellationToken);
        if (document is null)
        {
            return CheckOutcome.Fail(error!);
        }

        var shelves = new List<(string Title, Uri Href, int Size, int? Count)>();
        using (document)
        {
            var groups = Opds.Collection(document.RootElement, "groups").ToList();
            if (groups.Count == 0)
            {
                return Opds.Skip("The root feed has no groups, so the catalogue is probably empty.");
            }

            foreach (var group in groups)
            {
                var metadata = group.GetProperty("metadata");
                var title = Opds.Text(metadata, "title")!;
                var size = Opds.Collection(group, "publications").Count() + Opds.Collection(group, "navigation").Count();
                if (Opds.Href(group, "self", root) is not { } href)
                {
                    return CheckOutcome.Fail($"The '{title}' group has no self link to its full feed.");
                }

                shelves.Add((title, href, size, Opds.Number(metadata, "numberOfItems")));
            }
        }

        foreach (var (title, href, size, count) in shelves)
        {
            var (_, feed, feedError) = await Opds.FetchJsonAsync(context, href, Opds.FeedType, cancellationToken);
            if (feed is null)
            {
                return CheckOutcome.Fail(feedError!);
            }

            using (feed)
            {
                var total = Opds.Number(feed.RootElement.GetProperty("metadata"), "numberOfItems");
                if (total < size || (count is not null && total != count))
                {
                    return CheckOutcome.Fail($"The '{title}' group shows {size.ToString(CultureInfo.InvariantCulture)} items and advertises {count?.ToString(CultureInfo.InvariantCulture) ?? "no count"}, but {href} reports {total?.ToString(CultureInfo.InvariantCulture) ?? "none"}.");
                }
            }
        }

        return CheckOutcome.Pass();
    }
}

internal static partial class UriTemplate
{
    public static string Expand(string template, IReadOnlyDictionary<string, string> values) =>
        Expression().Replace(template, match =>
        {
            var operation = match.Groups["op"].Value;
            var pairs = match.Groups["vars"].Value.Split(',')
                .Where(values.ContainsKey)
                .Select(name => operation is "?" or "&" ? name + "=" + Uri.EscapeDataString(values[name]) : Uri.EscapeDataString(values[name]))
                .ToList();
            if (pairs.Count == 0)
            {
                return string.Empty;
            }

            var builder = new StringBuilder(operation);
            builder.Append(string.Join(operation is "?" or "&" ? "&" : ",", pairs));
            return builder.ToString();
        });

    [GeneratedRegex(@"\{(?<op>[?&]?)(?<vars>[A-Za-z0-9_,]+)\}")]
    private static partial Regex Expression();
}
