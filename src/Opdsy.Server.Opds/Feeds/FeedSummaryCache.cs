using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Opdsy.Server.Data;
using Opdsy.Server.Opds.Models;

namespace Opdsy.Server.Opds.Feeds;

internal sealed record FeedSummary(IReadOnlyList<int> Ids, IReadOnlyList<OpdsFacet> Facets, int StatusAll);

internal sealed class FeedSummaryCache(CatalogueVersion version) : IDisposable
{
    public const long Capacity = 2_000_000;

    private static readonly TimeSpan Idle = TimeSpan.FromMinutes(5);

    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = Capacity });

    public async Task<FeedSummary> GetAsync(HttpRequest request, PublicationQuery query, IReadOnlyList<int> libraryIds, int? userId, Func<CancellationToken, Task<FeedSummary>> build, CancellationToken cancellationToken)
    {
        var key = Key(request, query, libraryIds, userId);
        if (cache.TryGetValue(key, out FeedSummary? cached) && cached is not null)
        {
            return cached;
        }

        var summary = await build(cancellationToken);
        cache.Set(key, summary, new MemoryCacheEntryOptions { Size = summary.Ids.Count + 64, SlidingExpiration = Idle });
        return summary;
    }

    public void Dispose() => cache.Dispose();

    private string Key(HttpRequest request, PublicationQuery query, IReadOnlyList<int> libraryIds, int? userId)
    {
        var key = new StringBuilder()
            .Append(version.Catalogue.ToString(CultureInfo.InvariantCulture)).Append('|');
        if (query.DependsOnProgress)
        {
            key.Append(version.Progress.ToString(CultureInfo.InvariantCulture)).Append(':')
                .Append(userId?.ToString(CultureInfo.InvariantCulture) ?? "-");
        }

        return key.Append('|').AppendJoin(',', libraryIds)
            .Append('|').Append(request.Scheme).Append("://").Append(request.Host.ToUriComponent())
            .Append(request.PathBase.ToUriComponent()).Append(request.Path.ToUriComponent())
            .Append('|').Append(query.Feed.Title)
            .Append('|').Append(query.Parameters.QueryString())
            .Append('|').Append(query.Sort.ToString())
            .ToString();
    }
}
