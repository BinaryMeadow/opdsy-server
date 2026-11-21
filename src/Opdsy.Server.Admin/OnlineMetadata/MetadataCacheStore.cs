using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Metadata.Online;

namespace Opdsy.Server.Admin.OnlineMetadata;

public sealed class MetadataCacheStore(IServiceScopeFactory scopes, TimeProvider time) : IMetadataResponseStore
{
    private static readonly TimeSpan PurgeInterval = TimeSpan.FromHours(1);
    private DateTimeOffset lastPurge = DateTimeOffset.MinValue;

    public async Task<CachedResponse?> GetAsync(string key, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var entry = await db.MetadataCache.AsNoTracking().Where(e => e.Key == key && e.ExpiresAt > now).Select(e => new { e.Body }).FirstOrDefaultAsync(cancellationToken);
        return entry is null ? null : new CachedResponse(entry.Body);
    }

    public async Task SetAsync(string key, string provider, CachedResponse response, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var now = time.GetUtcNow();
        var entry = await db.MetadataCache.FirstOrDefaultAsync(e => e.Key == key, cancellationToken);
        if (entry is null)
        {
            db.MetadataCache.Add(new MetadataCacheEntry { Key = key, Provider = provider, Body = response.Body, CreatedAt = now, ExpiresAt = expiresAt });
        }
        else
        {
            entry.Body = response.Body;
            entry.CreatedAt = now;
            entry.ExpiresAt = expiresAt;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return;
        }

        if (now - lastPurge >= PurgeInterval)
        {
            lastPurge = now;
            await db.MetadataCache.Where(e => e.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
        }
    }

    public async Task<int> ClearAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        return await db.MetadataCache.ExecuteDeleteAsync(cancellationToken);
    }
}
