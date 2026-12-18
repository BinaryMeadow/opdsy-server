using System.Net;
using System.Text.Json;

namespace Opdsy.Server.Opds.Tests;

public sealed class FeedSnapshotTests : IAsyncLifetime
{
    private OpdsTestHost host = null!;

    public async ValueTask InitializeAsync()
    {
        host = await OpdsTestHost.StartAsync();
        await StandardCatalogue.SeedAsync(host);
        host.Access.UserId = 1;
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    [Theory]
    [InlineData("root", "/opds/v2")]
    [InlineData("libraries", "/opds/v2/libraries")]
    [InlineData("library", "/opds/v2/libraries/1")]
    [InlineData("publication", "/opds/v2/publications/1")]
    [InlineData("authors", "/opds/v2/authors")]
    [InlineData("contributor", "/opds/v2/contributors/2")]
    [InlineData("series-list", "/opds/v2/series")]
    [InlineData("series", "/opds/v2/series/1")]
    [InlineData("tags", "/opds/v2/tags")]
    [InlineData("languages", "/opds/v2/languages")]
    [InlineData("collections", "/opds/v2/collections")]
    [InlineData("collection", "/opds/v2/collections/1")]
    [InlineData("offline-library", "/opds/v2/libraries/2?page=1")]
    [InlineData("unavailable-publication", "/opds/v2/publications/2")]
    public async Task Feed_matches_snapshot(string name, string path)
    {
        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        await Snapshot.MatchJsonAsync(body, name);
    }

    [Fact]
    public async Task Navigation_feeds_only_count_visible_publications()
    {
        using var tags = await GetJsonAsync("/opds/v2/tags");
        var names = tags.RootElement.GetProperty("navigation").EnumerateArray().Select(n => n.GetProperty("title").GetString()).ToList();
        Assert.DoesNotContain("Hidden", names);
    }

    private async Task<JsonDocument> GetJsonAsync(string path)
    {
        var body = await host.Client.GetStringAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
        return JsonDocument.Parse(body);
    }
}
