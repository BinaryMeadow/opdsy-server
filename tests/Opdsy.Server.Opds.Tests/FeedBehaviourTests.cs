using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace Opdsy.Server.Opds.Tests;

public sealed class FeedBehaviourTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/opds/v2", "application/opds+json")]
    [InlineData("/opds/v2/authors", "application/opds+json")]
    [InlineData("/opds/v2/publications/1", "application/opds-publication+json")]
    public async Task Feeds_carry_validators_and_return_304(string path, string mediaType)
    {
        await using var host = await StartAsync();
        var uri = new Uri(path, UriKind.Relative);

        using var response = await host.Client.GetAsync(uri, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.Private);
        Assert.True(response.Headers.CacheControl?.NoCache);
        Assert.Contains("Accept", response.Headers.Vary);
        var tag = response.Headers.ETag!;
        var modified = response.Content.Headers.LastModified!.Value;

        using var byTag = new HttpRequestMessage(HttpMethod.Get, uri);
        byTag.Headers.IfNoneMatch.Add(tag);
        using var tagged = await host.Client.SendAsync(byTag, Token);
        Assert.Equal(HttpStatusCode.NotModified, tagged.StatusCode);
        Assert.Equal(tag, tagged.Headers.ETag);

        using var byDate = new HttpRequestMessage(HttpMethod.Get, uri);
        byDate.Headers.IfModifiedSince = modified;
        using var dated = await host.Client.SendAsync(byDate, Token);
        Assert.Equal(HttpStatusCode.NotModified, dated.StatusCode);

        using var mismatch = new HttpRequestMessage(HttpMethod.Get, uri);
        mismatch.Headers.TryAddWithoutValidation("If-None-Match", "\"other\"");
        mismatch.Headers.IfModifiedSince = modified;
        using var changed = await host.Client.SendAsync(mismatch, Token);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        using var older = new HttpRequestMessage(HttpMethod.Get, uri);
        older.Headers.IfModifiedSince = modified.AddDays(-1);
        using var refreshed = await host.Client.SendAsync(older, Token);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);

        using var wildcard = new HttpRequestMessage(HttpMethod.Get, uri);
        wildcard.Headers.TryAddWithoutValidation("If-None-Match", "*");
        using var any = await host.Client.SendAsync(wildcard, Token);
        Assert.Equal(HttpStatusCode.NotModified, any.StatusCode);
    }

    [Fact]
    public async Task Head_feed_returns_headers_without_a_body()
    {
        await using var host = await StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Head, new Uri("/opds/v2", UriKind.Relative));
        using var response = await host.Client.SendAsync(request, Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(response.Headers.ETag);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(Token));
    }

    [Theory]
    [InlineData("/opds/v2/libraries/99")]
    [InlineData("/opds/v2/contributors/99")]
    [InlineData("/opds/v2/series/99")]
    [InlineData("/opds/v2/tags/99")]
    [InlineData("/opds/v2/languages/de")]
    [InlineData("/opds/v2/publications/99")]
    [InlineData("/opds/v2/publications/4")]
    public async Task Unknown_resources_return_404_problem_details(string path)
    {
        await using var host = await StartAsync();

        using var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Every_link_in_the_catalogue_resolves()
    {
        await using var host = await StartAsync();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<(string Href, bool Facet)>([("http://localhost/opds/v2", false)]);

        while (queue.Count > 0)
        {
            var (href, facet) = queue.Dequeue();
            if (href == "http://localhost/opds/auth" || !seen.Add(href))
            {
                continue;
            }

            using var response = await host.Client.GetAsync(new Uri(href), Token);
            var authenticated = href.EndsWith("/progression", StringComparison.Ordinal) && response.StatusCode == System.Net.HttpStatusCode.Unauthorized;
            Assert.True(response.IsSuccessStatusCode || authenticated, $"{href} returned {(int)response.StatusCode}.");
            if (!facet && response.Content.Headers.ContentType?.MediaType?.EndsWith("+json", StringComparison.Ordinal) == true)
            {
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
                foreach (var link in Hrefs(document.RootElement, false))
                {
                    queue.Enqueue(link);
                }
            }
        }

        Assert.True(seen.Count > 20, $"Only {seen.Count} links were followed.");
        Assert.Contains(seen, h => h.Contains("/opds/v2/recent", StringComparison.Ordinal));
        Assert.Contains(seen, h => h.EndsWith("/progression", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Configured_title_is_used_for_the_root_feed()
    {
        await using var host = await OpdsTestHost.StartAsync(configure: s => s.Configure<OpdsOptions>(o => o.Title = "Home Shelf"));

        using var root = await PaginationTests.GetAsync(host, "/opds/v2");

        Assert.Equal("Home Shelf", root.RootElement.GetProperty("metadata").GetProperty("title").GetString());
    }

    private static IEnumerable<(string Href, bool Facet)> Hrefs(JsonElement element, bool facet)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("templated", out var templated) && templated.ValueKind == JsonValueKind.True)
                {
                    break;
                }

                foreach (var property in element.EnumerateObject())
                {
                    if (property.NameEquals("href") && property.Value.ValueKind == JsonValueKind.String)
                    {
                        yield return (property.Value.GetString()!, facet);
                    }
                    else
                    {
                        foreach (var href in Hrefs(property.Value, facet || property.NameEquals("facets")))
                        {
                            yield return href;
                        }
                    }
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    foreach (var href in Hrefs(item, facet))
                    {
                        yield return href;
                    }
                }

                break;
            default:
                break;
        }
    }

    private static async Task<OpdsTestHost> StartAsync()
    {
        var host = await OpdsTestHost.StartAsync();
        await StandardCatalogue.SeedAsync(host);
        return host;
    }
}
