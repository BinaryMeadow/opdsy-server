using System.Net;
using Opdsy.Server.Metadata.Online;
using Opdsy.Server.Metadata.Online.Providers;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Metadata.Tests;

internal sealed class MetadataHarness : IDisposable
{
    private readonly HttpClient client;

    public MetadataHarness(TimeProvider? time = null, MetadataHttpOptions? options = null, IMetadataResponseStore? store = null)
    {
        Time = time ?? TimeProvider.System;
        client = new HttpClient(Handler, disposeHandler: false);
        Cache = new MetadataResponseCache(store, Time);
        Http = new MetadataHttpClient(
            () => client,
            Cache,
            new ProviderThrottle(Time),
            Time,
            options ?? new MetadataHttpOptions { MinimumIntervalOverride = TimeSpan.Zero, RetryBaseDelay = TimeSpan.Zero });
    }

    public FakeHttpHandler Handler { get; } = new();

    public TimeProvider Time { get; }

    public MetadataResponseCache Cache { get; }

    public MetadataHttpClient Http { get; }

    public ProviderContext Context(string providerId, string? apiKey = null) =>
        new(Http, new EgressPolicy(true, [providerId]), apiKey);

    public void Dispose()
    {
        client.Dispose();
        Handler.Dispose();
    }
}

public sealed class MetadataHttpClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly OpenLibraryProvider Provider = new();

    private static MetadataRequest Request(string url) => new(new Uri(url), url);

    [Fact]
    public async Task Disabled_policy_blocks_every_request()
    {
        using var harness = new MetadataHarness();

        var error = await Assert.ThrowsAsync<OnlineMetadataException>(() =>
            harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/search.json?q=x"), EgressPolicy.Disabled, Ct));

        Assert.Equal(MetadataFailure.Disabled, error.Failure);
        Assert.Empty(harness.Handler.Requests);
    }

    [Fact]
    public async Task Provider_not_enabled_in_policy_is_blocked()
    {
        using var harness = new MetadataHarness();

        var error = await Assert.ThrowsAsync<OnlineMetadataException>(() =>
            harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/search.json?q=x"), new EgressPolicy(true, ["googlebooks"]), Ct));

        Assert.Equal(MetadataFailure.Disabled, error.Failure);
        Assert.Empty(harness.Handler.Requests);
    }

    [Theory]
    [InlineData("https://example.com/search.json")]
    [InlineData("http://openlibrary.org/search.json")]
    [InlineData("https://openlibrary.org:8443/search.json")]
    [InlineData("https://user@openlibrary.org/search.json")]
    [InlineData("https://127.0.0.1/search.json")]
    [InlineData("https://openlibrary.org.evil.example/search.json")]
    public async Task Hosts_outside_the_allowlist_are_blocked(string url)
    {
        using var harness = new MetadataHarness();

        var error = await Assert.ThrowsAsync<OnlineMetadataException>(() =>
            harness.Http.GetJsonAsync(Provider.Info, Request(url), harness.Context(Provider.Info.Id).Policy, Ct));

        Assert.Equal(MetadataFailure.Blocked, error.Failure);
        Assert.Empty(harness.Handler.Requests);
    }

    [Fact]
    public async Task Redirect_to_a_foreign_host_is_blocked()
    {
        using var harness = new MetadataHarness();
        harness.Handler.On(r => r.RequestUri!.Host == "openlibrary.org", _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri("https://169.254.169.254/latest/meta-data");
            return response;
        });

        var error = await Assert.ThrowsAsync<OnlineMetadataException>(() =>
            harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/isbn/1.json"), harness.Context(Provider.Info.Id).Policy, Ct));

        Assert.Equal(MetadataFailure.Blocked, error.Failure);
        Assert.Single(harness.Handler.Requests);
    }

    [Fact]
    public async Task Redirect_within_the_allowlist_is_followed()
    {
        using var harness = new MetadataHarness();
        harness.Handler.On(r => r.RequestUri!.AbsolutePath == "/isbn/1.json", _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri("/books/OL1M.json", UriKind.Relative);
            return response;
        }).OnJson("/books/OL1M.json", """{ "title": "Found" }""");

        using var document = await harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/isbn/1.json"), harness.Context(Provider.Info.Id).Policy, Ct);

        Assert.Equal("Found", document!.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Responses_are_cached_including_not_found()
    {
        using var harness = new MetadataHarness();
        harness.Handler.OnJson("found.json", """{ "ok": true }""").OnJson("missing.json", "{}", HttpStatusCode.NotFound);
        var policy = harness.Context(Provider.Info.Id).Policy;

        for (var i = 0; i < 3; i++)
        {
            using var found = await harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/found.json"), policy, Ct);
            using var missing = await harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/missing.json"), policy, Ct);
            Assert.NotNull(found);
            Assert.Null(missing);
        }

        Assert.Equal(1, harness.Handler.Count("found.json"));
        Assert.Equal(1, harness.Handler.Count("missing.json"));
    }

    [Fact]
    public async Task Cache_expires_after_its_lifetime()
    {
        var time = new ManualTimeProvider();
        using var harness = new MetadataHarness(time, new MetadataHttpOptions { MinimumIntervalOverride = TimeSpan.Zero, CacheDuration = TimeSpan.FromHours(1) });
        harness.Handler.OnJson("found.json", "{}");
        var policy = harness.Context(Provider.Info.Id).Policy;

        (await harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/found.json"), policy, Ct))!.Dispose();
        time.Advance(TimeSpan.FromMinutes(30));
        (await harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/found.json"), policy, Ct))!.Dispose();
        time.Advance(TimeSpan.FromMinutes(31));
        (await harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/found.json"), policy, Ct))!.Dispose();

        Assert.Equal(2, harness.Handler.Count("found.json"));
    }

    [Fact]
    public async Task Persisted_store_is_used_when_memory_is_empty()
    {
        var store = new MemoryStore();
        using (var first = new MetadataHarness(store: store))
        {
            first.Handler.OnJson("found.json", """{ "n": 1 }""");
            (await first.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/found.json"), first.Context(Provider.Info.Id).Policy, Ct))!.Dispose();
        }

        using var second = new MetadataHarness(store: store);
        using var document = await second.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/found.json"), second.Context(Provider.Info.Id).Policy, Ct);

        Assert.Equal(1, document!.RootElement.GetProperty("n").GetInt32());
        Assert.Empty(second.Handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Transient_failures_are_retried(HttpStatusCode status)
    {
        using var harness = new MetadataHarness();
        var calls = 0;
        harness.Handler.On(_ => true, _ => ++calls < 3 ? FakeHttpHandler.Json("{}", status) : FakeHttpHandler.Json("""{ "ok": true }"""));

        using var document = await harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/a.json"), harness.Context(Provider.Info.Id).Policy, Ct);

        Assert.NotNull(document);
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task Persistent_rate_limiting_is_reported()
    {
        using var harness = new MetadataHarness();
        harness.Handler.On(_ => true, _ => FakeHttpHandler.Json("{}", HttpStatusCode.TooManyRequests));

        var error = await Assert.ThrowsAsync<OnlineMetadataException>(() =>
            harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/a.json"), harness.Context(Provider.Info.Id).Policy, Ct));

        Assert.Equal(MetadataFailure.RateLimited, error.Failure);
        Assert.Equal(3, harness.Handler.Requests.Count);
    }

    [Fact]
    public async Task Unauthorised_is_not_retried()
    {
        using var harness = new MetadataHarness();
        harness.Handler.On(_ => true, _ => FakeHttpHandler.Json("{}", HttpStatusCode.Unauthorized));

        var error = await Assert.ThrowsAsync<OnlineMetadataException>(() =>
            harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/a.json"), harness.Context(Provider.Info.Id).Policy, Ct));

        Assert.Equal(MetadataFailure.Unauthorised, error.Failure);
        Assert.Single(harness.Handler.Requests);
    }

    [Fact]
    public async Task Oversized_responses_are_rejected()
    {
        using var harness = new MetadataHarness(options: new MetadataHttpOptions { MinimumIntervalOverride = TimeSpan.Zero, MaxJsonBytes = 64 });
        harness.Handler.OnJson("big.json", "{ \"text\": \"" + new string('a', 500) + "\" }");

        var error = await Assert.ThrowsAsync<OnlineMetadataException>(() =>
            harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/big.json"), harness.Context(Provider.Info.Id).Policy, Ct));

        Assert.Equal(MetadataFailure.TooLarge, error.Failure);
    }

    [Fact]
    public async Task Invalid_json_is_reported_and_not_cached()
    {
        using var harness = new MetadataHarness();
        harness.Handler.OnJson("bad.json", "<html>nope</html>");
        var policy = harness.Context(Provider.Info.Id).Policy;

        for (var i = 0; i < 2; i++)
        {
            var error = await Assert.ThrowsAsync<OnlineMetadataException>(() =>
                harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/bad.json"), policy, Ct));
            Assert.Equal(MetadataFailure.InvalidResponse, error.Failure);
        }

        Assert.Equal(2, harness.Handler.Count("bad.json"));
    }

    [Fact]
    public async Task Open_library_covers_redirected_through_the_internet_archive_are_followed()
    {
        using var harness = new MetadataHarness();
        harness.Handler.On(r => r.RequestUri!.Host == "covers.openlibrary.org", _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri("https://archive.org/download/l_covers_0010/l_covers_0010_19.zip/0010197083-L.jpg");
            return response;
        }).On(r => r.RequestUri!.Host == "archive.org", _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri("https://ia800404.us.archive.org/view_archive.php?archive=l_covers_0010_19.zip&file=0010197083-L.jpg");
            return response;
        }).OnBytes("ia800404.us.archive.org/view_archive.php", TestImages.Png(4, 4), "image/png");

        var image = await harness.Http.GetImageAsync(Provider.Info, new Uri("https://covers.openlibrary.org/b/id/10197083-L.jpg?default=false"), harness.Context(Provider.Info.Id).Policy, Ct);

        Assert.Equal("image/png", image.MediaType);
        Assert.Equal(3, harness.Handler.Requests.Count);
    }

    [Fact]
    public async Task Images_must_come_from_image_hosts_with_an_image_content_type()
    {
        using var harness = new MetadataHarness();
        harness.Handler.OnBytes("covers.openlibrary.org/b/id/1", TestImages.Png(4, 4), "image/png")
            .OnBytes("covers.openlibrary.org/b/id/2", "<html></html>"u8.ToArray(), "text/html");
        var policy = harness.Context(Provider.Info.Id).Policy;

        var image = await harness.Http.GetImageAsync(Provider.Info, new Uri("https://covers.openlibrary.org/b/id/1-L.jpg"), policy, Ct);
        var html = await Assert.ThrowsAsync<OnlineMetadataException>(() =>
            harness.Http.GetImageAsync(Provider.Info, new Uri("https://covers.openlibrary.org/b/id/2-L.jpg"), policy, Ct));
        var foreign = await Assert.ThrowsAsync<OnlineMetadataException>(() =>
            harness.Http.GetImageAsync(Provider.Info, new Uri("https://example.com/cover.png"), policy, Ct));

        Assert.Equal("image/png", image.MediaType);
        Assert.NotEmpty(image.Data);
        Assert.Equal(MetadataFailure.InvalidResponse, html.Failure);
        Assert.Equal(MetadataFailure.Blocked, foreign.Failure);
    }

    [Fact]
    public async Task Throttle_spaces_requests_for_the_same_provider_only()
    {
        var time = new ManualTimeProvider();
        var throttle = new ProviderThrottle(time);

        using (await throttle.AcquireAsync("a", TimeSpan.FromSeconds(1), Ct))
        {
        }

        var second = throttle.AcquireAsync("a", TimeSpan.FromSeconds(1), Ct);
        var other = throttle.AcquireAsync("b", TimeSpan.FromSeconds(1), Ct);

        Assert.True(other.IsCompleted);
        Assert.False(second.IsCompleted);
        time.Advance(TimeSpan.FromMilliseconds(500));
        Assert.False(second.IsCompleted);
        time.Advance(TimeSpan.FromMilliseconds(600));
        (await second.WaitAsync(TimeSpan.FromSeconds(5), Ct)).Dispose();
        (await other).Dispose();
    }

    [Fact]
    public async Task Busy_provider_is_skipped_but_cached_answers_and_pinned_providers_still_work()
    {
        var time = new ManualTimeProvider();
        using var harness = new MetadataHarness(time, new MetadataHttpOptions { MinimumIntervalOverride = TimeSpan.FromSeconds(3), RetryBaseDelay = TimeSpan.Zero });
        harness.Handler.OnJson("a.json", "{}").OnJson("b.json", "{}");
        var policy = harness.Context(Provider.Info.Id).Policy;
        (await harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/a.json"), policy, Ct))!.Dispose();

        using (MetadataHttpClient.SkipBusyProviders([]))
        {
            var busy = await Assert.ThrowsAsync<OnlineMetadataException>(() =>
                harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/b.json"), policy, Ct));
            Assert.Equal(MetadataFailure.Busy, busy.Failure);
            (await harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/a.json"), policy, Ct))!.Dispose();
        }

        Assert.Equal(0, harness.Handler.Count("b.json"));
        using (MetadataHttpClient.SkipBusyProviders([Provider.Info.Id]))
        {
            var pinned = harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/b.json"), policy, Ct);
            Assert.False(pinned.IsCompleted);
            time.Advance(TimeSpan.FromSeconds(4));
            (await pinned.WaitAsync(TimeSpan.FromSeconds(5), Ct))!.Dispose();
        }

        Assert.Equal(1, harness.Handler.Count("b.json"));
    }

    [Fact]
    public async Task Follow_up_requests_wait_once_a_provider_has_started_answering()
    {
        var time = new ManualTimeProvider();
        using var harness = new MetadataHarness(time, new MetadataHttpOptions { MinimumIntervalOverride = TimeSpan.FromSeconds(1), RetryBaseDelay = TimeSpan.Zero });
        harness.Handler.OnJson("a.json", "{}").OnJson("b.json", "{}");
        var policy = harness.Context(Provider.Info.Id).Policy;

        using (MetadataHttpClient.SkipBusyProviders([]))
        {
            (await harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/a.json"), policy, Ct))!.Dispose();
            var follow = harness.Http.GetJsonAsync(Provider.Info, Request("https://openlibrary.org/b.json"), policy, Ct);
            Assert.False(follow.IsCompleted);
            time.Advance(TimeSpan.FromSeconds(2));
            (await follow.WaitAsync(TimeSpan.FromSeconds(5), Ct))!.Dispose();
        }

        Assert.Equal(1, harness.Handler.Count("b.json"));
    }

    private sealed class MemoryStore : IMetadataResponseStore
    {
        private readonly Dictionary<string, (CachedResponse Response, DateTimeOffset Expires)> entries = [];

        public Task<CachedResponse?> GetAsync(string key, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(entries.TryGetValue(key, out var entry) && entry.Expires > now ? entry.Response : null);

        public Task SetAsync(string key, string provider, CachedResponse response, DateTimeOffset expires, CancellationToken cancellationToken)
        {
            entries[key] = (response, expires);
            return Task.CompletedTask;
        }
    }
}
