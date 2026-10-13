using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Opds.Models;

namespace Opdsy.Server.Opds.Feeds;

internal interface IRootGroupProvider
{
    int Order { get; }

    Task<OpdsGroup?> BuildAsync(OpdsUrls urls, CancellationToken cancellationToken);
}

internal sealed class RecentlyAddedGroup(CatalogueQueries queries) : IRootGroupProvider
{
    public const int Size = 10;

    public int Order => 200;

    public async Task<OpdsGroup?> BuildAsync(OpdsUrls urls, CancellationToken cancellationToken)
    {
        var visible = queries.Visible();
        var total = await visible.CountAsync(cancellationToken);
        if (total == 0)
        {
            return null;
        }

        var ids = await queries.ByAdded(visible)
            .OrderByDescending(r => r.Key).ThenByDescending(r => r.Id)
            .Take(Size).Select(r => r.Id)
            .ToListAsync(cancellationToken);
        var publications = await queries.LoadAsync(ids, cancellationToken);
        return new OpdsGroup
        {
            Metadata = new FeedMetadata { Title = PublicationFeeds.RecentTitle, NumberOfItems = total },
            Links = [FeedComposer.Link(urls.Recent(), "self")],
            Publications = [.. publications.Select(p => PublicationMapper.Map(p, urls))],
        };
    }
}

internal sealed class ContinueReadingGroup(CatalogueQueries queries) : IRootGroupProvider
{
    public const int Size = 10;

    public int Order => 100;

    public async Task<OpdsGroup?> BuildAsync(OpdsUrls urls, CancellationToken cancellationToken)
    {
        if (queries.Scope.UserId is null)
        {
            return null;
        }

        var inProgress = queries.InProgress();
        var total = await inProgress.CountAsync(cancellationToken);
        if (total == 0)
        {
            return null;
        }

        var ids = await queries.ByLastRead(inProgress)
            .OrderByDescending(r => r.Key).ThenByDescending(r => r.Id)
            .Take(Size).Select(r => r.Id)
            .ToListAsync(cancellationToken);
        var publications = await queries.LoadAsync(ids, cancellationToken);
        return new OpdsGroup
        {
            Metadata = new FeedMetadata { Title = PublicationFeeds.ContinueReadingTitle, NumberOfItems = total },
            Links = [FeedComposer.Link(urls.Reading(), "self")],
            Publications = [.. publications.Select(p => PublicationMapper.Map(p, urls))],
        };
    }
}
