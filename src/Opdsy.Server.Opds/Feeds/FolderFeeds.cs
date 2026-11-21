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
            .Select(l => new { l.Id, l.Name, l.Position, Count = files.Where(f => f.LibraryId == l.Id).Select(f => f.PublicationId).Distinct().Count() })
            .ToListAsync(cancellationToken);
        var entries = rows
            .OrderBy(r => r.Position).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Id)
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

        if (FolderTree.Normalise(path) is not { } folder
            || await FolderTree.ChildrenAsync(queries, id, folder, cancellationToken) is not { } counts)
        {
            return Problems.NotFound("The folder does not exist.");
        }

        var urls = new OpdsUrls(context.Request);
        var children = counts.Select(c => FeedComposer.Navigation(urls.LibraryFolder(id, c.Path), c.Name, c.Count)).ToList();
        var title = folder.Length == 0 ? name : folder[(folder.LastIndexOf('/') + 1)..];
        var visible = queries.Visible().Where(p => p.Files.Any(f => f.LibraryId == id && !f.IsMissing && f.FolderPath == folder));
        return await publications.ListAsync(context, PublicationFeeds.Browse(title, visible), cancellationToken, navigation: children);
    }
}
