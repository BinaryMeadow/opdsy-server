using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Opds.Http;
using Opdsy.Server.Opds.Models;

namespace Opdsy.Server.Opds.Feeds;

internal sealed class FolderFeeds(CatalogueQueries queries, PublicationFeeds publications)
{
    public const string FoldersTitle = "Folders";

    public async Task<IResult> FoldersAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var urls = new OpdsUrls(context.Request);
        var files = queries.VisibleFiles().Where(f => f.FolderPath != null);
        var rows = await queries.Libraries()
            .Select(l => new { l.Id, l.Name, Count = files.Where(f => f.LibraryId == l.Id).Select(f => f.PublicationId).Distinct().Count() })
            .ToListAsync(cancellationToken);
        var entries = rows
            .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Id)
            .Select(r => FeedComposer.Navigation(urls.LibraryFolder(r.Id, ""), r.Name, r.Count))
            .ToList();
        var modified = await queries.CatalogueModifiedAsync(cancellationToken);
        var feed = new OpdsFeed
        {
            Metadata = new FeedMetadata { Title = FoldersTitle, Modified = HttpCaching.Truncate(modified), NumberOfItems = entries.Count },
            Links = FeedComposer.BaseLinks(urls),
            Navigation = FeedComposer.NavigationOrFallback(entries, urls, "Nothing to browse yet"),
        };
        return FeedComposer.Result(feed, modified);
    }

    public async Task<IResult> FolderAsync(HttpContext context, int id, string? path, CancellationToken cancellationToken)
    {
        var name = await queries.Libraries().Where(l => l.Id == id).Select(l => l.Name).FirstOrDefaultAsync(cancellationToken);
        if (name is null)
        {
            return await queries.LibraryExistsAsync(id, cancellationToken)
                ? queries.Scope.Denied()
                : Problems.NotFound("The library does not exist.");
        }

        if (Normalise(path) is not { } folder)
        {
            return Problems.NotFound("The folder does not exist.");
        }

        var counts = await CountsAsync(id, folder, cancellationToken);
        if (folder.Length > 0 && counts.Count == 0)
        {
            return Problems.NotFound("The folder does not exist.");
        }

        var urls = new OpdsUrls(context.Request);
        var prefix = folder.Length == 0 ? "" : folder + "/";
        var children = counts
            .Where(c => c.Path.Length > prefix.Length)
            .GroupBy(c => c.Path[prefix.Length..].Split('/')[0], StringComparer.Ordinal)
            .Select(g => (Name: g.Key, Count: g.Sum(c => c.Count)))
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => FeedComposer.Navigation(urls.LibraryFolder(id, prefix + c.Name), c.Name, c.Count))
            .ToList();
        var title = folder.Length == 0 ? name : folder[(folder.LastIndexOf('/') + 1)..];
        var visible = queries.Visible().Where(p => p.Files.Any(f => f.LibraryId == id && !f.IsMissing && f.FolderPath == folder));
        return await publications.ListAsync(context, PublicationFeeds.Browse(title, visible), cancellationToken, navigation: children);
    }

    private async Task<List<FolderCount>> CountsAsync(int id, string folder, CancellationToken cancellationToken)
    {
        var prefix = folder + "/";
        var files = queries.VisibleFiles().Where(f => f.LibraryId == id && f.FolderPath != null);
        if (folder.Length > 0)
        {
            files = files.Where(f => f.FolderPath == folder || f.FolderPath!.StartsWith(prefix));
        }

        var rows = await files
            .GroupBy(f => f.FolderPath!)
            .Select(g => new FolderCount(g.Key, g.Select(f => f.PublicationId).Distinct().Count()))
            .ToListAsync(cancellationToken);
        return folder.Length == 0
            ? rows
            : [.. rows.Where(r => string.Equals(r.Path, folder, StringComparison.Ordinal) || r.Path.StartsWith(prefix, StringComparison.Ordinal))];
    }

    private static string? Normalise(string? path)
    {
        var trimmed = (path ?? "").Trim('/');
        if (trimmed.Length == 0)
        {
            return "";
        }

        return trimmed.Split('/').Any(s => s.Length == 0 || s is "." or "..") ? null : trimmed;
    }

    private sealed record FolderCount(string Path, int Count);
}
