using System.Net;
using System.Text.Json;

namespace Opdsy.Server.Opds.Tests;

public sealed class CollectionFeedTests : IAsyncLifetime
{
    private OpdsTestHost host = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        host = await OpdsTestHost.StartAsync();
        await StandardCatalogue.SeedAsync(host);
        host.Access.UserId = 1;
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    [Fact]
    public async Task A_collection_lists_only_items_in_libraries_the_user_can_see()
    {
        host.Access.LibraryIds = new HashSet<int> { 2 };

        using var list = await GetJsonAsync("/opds/v2/collections");
        using var feed = await GetJsonAsync("/opds/v2/collections/1");

        var entry = Assert.Single(list.RootElement.GetProperty("navigation").EnumerateArray());
        Assert.Equal(1, entry.GetProperty("properties").GetProperty("numberOfItems").GetInt32());
        var publication = Assert.Single(feed.RootElement.GetProperty("publications").EnumerateArray());
        Assert.Equal("Catalogue of Shelves", publication.GetProperty("metadata").GetProperty("title").GetString());
    }

    [Fact]
    public async Task A_collection_without_visible_items_is_hidden()
    {
        host.Access.LibraryIds = new HashSet<int>();

        using var root = await GetJsonAsync("/opds/v2");
        using var hidden = await host.Client.GetAsync(new Uri("/opds/v2/collections/1", UriKind.Relative), Token);
        using var orphaned = await host.Client.GetAsync(new Uri("/opds/v2/collections/2", UriKind.Relative), Token);

        var collections = root.RootElement.GetProperty("navigation").EnumerateArray().Single(n => n.GetProperty("title").GetString() == "Collections");
        Assert.Equal(0, collections.GetProperty("properties").GetProperty("numberOfItems").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, orphaned.StatusCode);
    }

    [Fact]
    public async Task An_empty_collection_opens_with_no_publications()
    {
        await host.SeedAsync(db =>
        {
            db.Collections.Add(new Opdsy.Server.Data.Entities.Collection { Uid = Guid.NewGuid(), OwnerUserId = 1, Name = "New shelf", CreatedAt = DateTimeOffset.UnixEpoch, UpdatedAt = DateTimeOffset.UnixEpoch });
            return db.SaveChangesAsync(Token);
        });

        using var feed = await GetJsonAsync("/opds/v2/collections/3");

        Assert.Equal("New shelf", feed.RootElement.GetProperty("metadata").GetProperty("title").GetString());
        Assert.False(feed.RootElement.TryGetProperty("publications", out var items) && items.GetArrayLength() > 0);
    }

    [Fact]
    public async Task A_collection_keeps_its_curated_order_until_another_sort_is_chosen()
    {
        using var curated = await GetJsonAsync("/opds/v2/collections/1");
        using var byAdded = await GetJsonAsync("/opds/v2/collections/1?sort=added");
        using var invalid = await host.Client.GetAsync(new Uri("/opds/v2/series/1?sort=collection", UriKind.Relative), Token);

        Assert.Equal(["Catalogue of Shelves", "The Lantern Keeper"], Titles(curated));
        Assert.Equal(2, Titles(byAdded).Count);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    private static List<string?> Titles(JsonDocument feed) =>
        [.. feed.RootElement.GetProperty("publications").EnumerateArray().Select(p => p.GetProperty("metadata").GetProperty("title").GetString())];

    private async Task<JsonDocument> GetJsonAsync(string path)
    {
        var body = await host.Client.GetStringAsync(new Uri(path, UriKind.Relative), Token);
        return JsonDocument.Parse(body);
    }
}
