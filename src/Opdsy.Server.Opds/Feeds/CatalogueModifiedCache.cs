using Opdsy.Server.Data;

namespace Opdsy.Server.Opds.Feeds;

internal sealed class CatalogueModifiedCache(CatalogueVersion version)
{
    private Snapshot? cached;

    public async Task<DateTimeOffset> GetAsync(Func<CancellationToken, Task<DateTimeOffset>> load, CancellationToken cancellationToken)
    {
        var stamp = new Stamp(version.Catalogue, version.Progress, version.Scans);
        if (Volatile.Read(ref cached) is { } snapshot && snapshot.Stamp == stamp)
        {
            return snapshot.Value;
        }

        var value = await load(cancellationToken);
        Volatile.Write(ref cached, new Snapshot(stamp, value));
        return value;
    }

    private readonly record struct Stamp(long Catalogue, long Progress, long Scans);

    private sealed record Snapshot(Stamp Stamp, DateTimeOffset Value);
}
