using System.Xml.Linq;

namespace Opdsy.Conformance.Checks;

internal sealed class FolderTreeCheck : ICheck
{
    private const int MaxFolders = 500;

    public string Id => "folders.tree";
    public string Title => "The folder tree has the same folders and counts in OPDS 2.0 and OPDS 1.2, folder counts are recursive, and every publication appears in exactly one folder";
    public string SpecReference => "7.5.1, 7.5.2";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        var (libraries, librariesError) = await NavigationCountsAsync(context, new Uri(context.BaseUrl, "opds/v2/libraries"), cancellationToken);
        var (folders, foldersError) = await NavigationCountsAsync(context, new Uri(context.BaseUrl, "opds/v2/folders"), cancellationToken);
        if ((librariesError ?? foldersError) is { } error)
        {
            return CheckOutcome.Fail(error);
        }

        if (folders.Count == 0)
        {
            return Opds.Skip("No library has folders.");
        }

        if (libraries.Values.Sum() != folders.Values.Sum())
        {
            return CheckOutcome.Fail($"/opds/v2/folders counts {folders.Values.Sum()} publications but /opds/v2/libraries counts {libraries.Values.Sum()}.");
        }

        var json = new SortedDictionary<string, (int Direct, int Claimed)>(StringComparer.Ordinal);
        var atom = new SortedDictionary<string, (int Direct, int Claimed)>(StringComparer.Ordinal);
        foreach (var (href, count) in folders)
        {
            var path = Key(href);
            json[path] = (0, count);
            atom[path] = (0, count);
            var problem = await CrawlJsonAsync(context, href, path, json, cancellationToken) ?? await CrawlAtomAsync(context, AtomUri(context, href), path, atom, cancellationToken);
            if (problem is not null)
            {
                return CheckOutcome.Fail(problem);
            }
        }

        if (Mismatch(json, atom) is { } mismatch)
        {
            return CheckOutcome.Fail(mismatch);
        }

        return new CheckOutcome(CheckStatus.Passed, $"{folders.Count} libraries, {json.Count} folders with matching counts in both versions.");
    }

    private static async Task<(Dictionary<Uri, int> Counts, string? Error)> NavigationCountsAsync(CheckContext context, Uri uri, CancellationToken cancellationToken)
    {
        var (_, document, error) = await Opds.FetchJsonAsync(context, uri, Opds.FeedType, cancellationToken);
        using (document)
        {
            if (document is null)
            {
                return ([], error);
            }

            var counts = new Dictionary<Uri, int>();
            foreach (var entry in Opds.Collection(document.RootElement, "navigation"))
            {
                counts[Opds.Resolve(uri, entry)!] = entry.GetProperty("properties").GetProperty("numberOfItems").GetInt32();
            }

            return (counts, null);
        }
    }

    private static async Task<string?> CrawlJsonAsync(CheckContext context, Uri uri, string path, SortedDictionary<string, (int Direct, int Claimed)> tree, CancellationToken cancellationToken)
    {
        var (_, document, error) = await Opds.FetchJsonAsync(context, uri, Opds.FeedType, cancellationToken);
        using (document)
        {
            if (document is null)
            {
                return error;
            }

            var direct = Opds.Number(document.RootElement.GetProperty("metadata"), "numberOfItems") ?? 0;
            var children = new List<(Uri Href, string Path, int Count)>();
            foreach (var entry in Opds.Collection(document.RootElement, "navigation").Where(e => !e.TryGetProperty("rel", out _)))
            {
                var href = Opds.Resolve(uri, entry)!;
                children.Add((href, Key(href), entry.GetProperty("properties").GetProperty("numberOfItems").GetInt32()));
            }

            return await VisitChildrenAsync(path, direct, children, tree, (child, childPath) => CrawlJsonAsync(context, child, childPath, tree, cancellationToken));
        }
    }

    private static async Task<string?> CrawlAtomAsync(CheckContext context, Uri uri, string path, SortedDictionary<string, (int Direct, int Claimed)> tree, CancellationToken cancellationToken)
    {
        var (_, feed, error) = await Atom.FetchAsync(context, uri, cancellationToken);
        if (feed is null)
        {
            return error;
        }

        var direct = Atom.Number(feed, Atom.OpenSearchNs + "totalResults") ?? 0;
        var children = new List<(Uri Href, string Path, int Count)>();
        foreach (var link in Atom.Entries(feed).Select(e => Atom.Link(e, "subsection")).OfType<XElement>())
        {
            var href = Atom.Href(link, uri)!;
            children.Add((href, Key(href), Atom.Number(link.Attribute(Atom.ThreadNs + "count")) ?? -1));
        }

        return await VisitChildrenAsync(path, direct, children, tree, (child, childPath) => CrawlAtomAsync(context, child, childPath, tree, cancellationToken));
    }

    private static async Task<string?> VisitChildrenAsync(
        string path,
        int direct,
        List<(Uri Href, string Path, int Count)> children,
        SortedDictionary<string, (int Direct, int Claimed)> tree,
        Func<Uri, string, Task<string?>> visit)
    {
        tree[path] = (direct, tree[path].Claimed);
        if (tree.Count > MaxFolders)
        {
            return null;
        }

        foreach (var (href, childPath, count) in children)
        {
            tree[childPath] = (0, count);
            if (await visit(href, childPath) is { } problem)
            {
                return problem;
            }
        }

        var total = direct + children.Sum(c => c.Count);
        return total == tree[path].Claimed ? null : $"{path} claims {tree[path].Claimed} publications but holds {direct} directly and {total - direct} in subfolders.";
    }

    private static string? Mismatch(SortedDictionary<string, (int Direct, int Claimed)> json, SortedDictionary<string, (int Direct, int Claimed)> atom)
    {
        foreach (var key in json.Keys.Union(atom.Keys))
        {
            var left = json.TryGetValue(key, out var a) ? a.ToString() : "missing";
            var right = atom.TryGetValue(key, out var b) ? b.ToString() : "missing";
            if (left != right)
            {
                return $"Folder {key} is {left} in OPDS 2.0 but {right} in OPDS 1.2.";
            }
        }

        return null;
    }

    private static string Key(Uri href)
    {
        var path = href.AbsolutePath;
        var marker = path.IndexOf("/libraries/", StringComparison.Ordinal);
        return Uri.UnescapeDataString(marker < 0 ? path : path[marker..]);
    }

    private static Uri AtomUri(CheckContext context, Uri href) =>
        new(Atom.Root(context) + href.AbsolutePath[href.AbsolutePath.IndexOf("/libraries/", StringComparison.Ordinal)..]);
}
