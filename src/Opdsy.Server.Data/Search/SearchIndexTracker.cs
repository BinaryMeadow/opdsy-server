using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Data.Search;

internal sealed class SearchIndexTracker
{
    private readonly HashSet<int> ids = [];
    private readonly List<(EntityEntry Entry, string Property)> deferred = [];

    public bool IsEmpty => ids.Count == 0 && deferred.Count == 0;

    public static SearchIndexTracker Capture(ChangeTracker tracker)
    {
        var pending = new SearchIndexTracker();
        foreach (var entry in tracker.Entries())
        {
            if ((entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted) && KeyProperty(entry) is { } property)
            {
                pending.Track(entry, property);
            }
        }

        return pending;
    }

    public IReadOnlyCollection<int> Resolve()
    {
        foreach (var (entry, property) in deferred)
        {
            if (entry.Property(property).CurrentValue is int id && id > 0)
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    private void Track(EntityEntry entry, string property)
    {
        if (entry.State != EntityState.Deleted)
        {
            deferred.Add((entry, property));
        }
        else if (entry.Entity is not Publication && entry.Property(property).OriginalValue is int id)
        {
            ids.Add(id);
        }
    }

    private static string? KeyProperty(EntityEntry entry) => entry.Metadata.ClrType switch
    {
        var t when t == typeof(Publication) => nameof(Publication.Id),
        var t when t == typeof(PublicationContributor) => nameof(PublicationContributor.PublicationId),
        var t when t == typeof(PublicationGroup) => "PublicationId",
        _ when entry.Metadata.Name == "PublicationTag" => "PublicationsId",
        _ => null,
    };
}
