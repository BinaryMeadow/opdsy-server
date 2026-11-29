using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Opdsy.Server.Metadata.Online;

public sealed record MetadataHttpOptions
{
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(15);
    public TimeSpan CacheDuration { get; init; } = TimeSpan.FromDays(7);
    public TimeSpan NotFoundCacheDuration { get; init; } = TimeSpan.FromDays(1);
    public long MaxJsonBytes { get; init; } = 4 * 1024 * 1024;
    public long MaxImageBytes { get; init; } = 10 * 1024 * 1024;
    public int MaxRetries { get; init; } = 2;
    public TimeSpan RetryBaseDelay { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan MaxRetryDelay { get; init; } = TimeSpan.FromSeconds(10);
    public int MaxRedirects { get; init; } = 3;
    public TimeSpan? MinimumIntervalOverride { get; init; }
}

public sealed class MetadataHttpClient(
    Func<HttpClient> clientFactory,
    MetadataResponseCache cache,
    ProviderThrottle throttle,
    TimeProvider time,
    MetadataHttpOptions options)
{
    private static readonly AsyncLocal<BusySkip?> CurrentSkip = new();

    public MetadataHttpOptions Options => options;

    public static IDisposable SkipBusyProviders(IEnumerable<string> exempt)
    {
        var previous = CurrentSkip.Value;
        CurrentSkip.Value = new BusySkip(exempt);
        return new SkipRestore(previous);
    }

    internal static void RestoreSkip(BusySkip? previous) => CurrentSkip.Value = previous;

    public async Task<JsonDocument?> GetJsonAsync(MetadataProviderInfo provider, MetadataRequest request, EgressPolicy policy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(policy);
        EnsureAllowed(provider, policy, request.Uri, image: false);
        var key = MetadataResponseCache.Key(provider.Id, request.CacheKey);
        var cached = await cache.GetAsync(key, cancellationToken);
        var fresh = cached is null;
        cached ??= new CachedResponse(await FetchAsync(provider, request, policy, cancellationToken));
        if (cached.Body is null)
        {
            if (fresh)
            {
                await cache.SetAsync(key, provider.Id, cached, options.NotFoundCacheDuration, cancellationToken);
            }

            return null;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(cached.Body, new JsonDocumentOptions { MaxDepth = 64 });
        }
        catch (JsonException exception)
        {
            throw new OnlineMetadataException(provider.Id, MetadataFailure.InvalidResponse, $"{provider.Name} returned a response that is not valid JSON.", exception);
        }

        if (fresh && (request.IsCacheable?.Invoke(document.RootElement) ?? true))
        {
            await cache.SetAsync(key, provider.Id, cached, options.CacheDuration, cancellationToken);
        }

        return document;
    }

    public async Task<FetchedImage> GetImageAsync(MetadataProviderInfo provider, Uri uri, EgressPolicy policy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(uri);
        ArgumentNullException.ThrowIfNull(policy);
        EnsureAllowed(provider, policy, uri, image: true);
        using var response = await SendAsync(provider, new MetadataRequest(uri, uri.AbsoluteUri) { AllowNotFound = false }, policy, image: true, cancellationToken);
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is null || !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            throw new OnlineMetadataException(provider.Id, MetadataFailure.InvalidResponse, $"{provider.Name} returned a cover that is not an image.");
        }

        var data = await ReadBoundedAsync(provider, response, options.MaxImageBytes, cancellationToken);
        return new FetchedImage(data, mediaType.ToLowerInvariant());
    }

    private async Task<string?> FetchAsync(MetadataProviderInfo provider, MetadataRequest request, EgressPolicy policy, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(provider, request, policy, image: false, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        var data = await ReadBoundedAsync(provider, response, options.MaxJsonBytes, cancellationToken);
        return Encoding.UTF8.GetString(data);
    }

    private async Task<HttpResponseMessage> SendAsync(MetadataProviderInfo provider, MetadataRequest request, EgressPolicy policy, bool image, CancellationToken cancellationToken)
    {
        var uri = request.Uri;
        var method = request.JsonBody is null ? HttpMethod.Get : HttpMethod.Post;
        for (var hop = 0; ; hop++)
        {
            var response = await SendWithRetryAsync(provider, request, uri, method, cancellationToken);
            if (!IsRedirect(response.StatusCode))
            {
                return Check(provider, request, response);
            }

            var location = response.Headers.Location;
            response.Dispose();
            if (hop >= options.MaxRedirects || location is null)
            {
                throw new OnlineMetadataException(provider.Id, MetadataFailure.InvalidResponse, $"{provider.Name} redirected too many times.");
            }

            uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
            EnsureAllowed(provider, policy, uri, image);
            method = HttpMethod.Get;
            request = request with { JsonBody = null };
        }
    }

    private async Task<IDisposable> AcquireAsync(MetadataProviderInfo provider, int attempt, CancellationToken cancellationToken)
    {
        var interval = options.MinimumIntervalOverride ?? provider.MinimumInterval;
        var skip = CurrentSkip.Value;
        if (attempt > 0 || skip is null || !skip.MaySkip(provider.Id))
        {
            return await throttle.AcquireAsync(provider.Id, interval, cancellationToken);
        }

        var lease = throttle.TryAcquire(provider.Id, interval)
            ?? throw new OnlineMetadataException(provider.Id, MetadataFailure.Busy, $"{provider.Name} was busy, so other sources were used.");
        skip.Started(provider.Id);
        return lease;
    }

    private async Task<HttpResponseMessage> SendWithRetryAsync(MetadataProviderInfo provider, MetadataRequest request, Uri uri, HttpMethod method, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            HttpResponseMessage response;
            using (await AcquireAsync(provider, attempt, cancellationToken))
            {
                response = await SendOnceAsync(provider, request, uri, method, cancellationToken);
            }

            var retryable = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
            if (!retryable || attempt >= options.MaxRetries)
            {
                return response;
            }

            var delay = RetryDelay(response, attempt);
            response.Dispose();
            await Task.Delay(delay, time, cancellationToken);
        }
    }

    private async Task<HttpResponseMessage> SendOnceAsync(MetadataProviderInfo provider, MetadataRequest request, Uri uri, HttpMethod method, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(method, uri);
        foreach (var (name, value) in request.Headers)
        {
            message.Headers.TryAddWithoutValidation(name, value);
        }

        if (request.JsonBody is not null)
        {
            message.Content = new StringContent(request.JsonBody, Encoding.UTF8, "application/json");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.RequestTimeout);
        try
        {
            var client = clientFactory();
            return await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new OnlineMetadataException(provider.Id, MetadataFailure.Unavailable, $"{provider.Name} did not respond in time.");
        }
        catch (HttpRequestException)
        {
            throw new OnlineMetadataException(provider.Id, MetadataFailure.Unavailable, $"{provider.Name} could not be reached.");
        }
    }

    private TimeSpan RetryDelay(HttpResponseMessage response, int attempt)
    {
        var retryAfter = response.Headers.RetryAfter;
        var delay = retryAfter?.Delta
            ?? (retryAfter?.Date is { } date ? date - time.GetUtcNow() : options.RetryBaseDelay * Math.Pow(2, attempt));
        if (delay < TimeSpan.Zero)
        {
            delay = TimeSpan.Zero;
        }

        return delay > options.MaxRetryDelay ? options.MaxRetryDelay : delay;
    }

    private static HttpResponseMessage Check(MetadataProviderInfo provider, MetadataRequest request, HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode || (response.StatusCode == HttpStatusCode.NotFound && request.AllowNotFound))
        {
            return response;
        }

        var status = response.StatusCode;
        response.Dispose();
        var (failure, text) = status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => (MetadataFailure.Unauthorised, "rejected the API key or token"),
            HttpStatusCode.TooManyRequests => (MetadataFailure.RateLimited, "is rate limiting requests"),
            >= HttpStatusCode.InternalServerError => (MetadataFailure.Unavailable, "is unavailable"),
            _ => (MetadataFailure.InvalidResponse, "rejected the request"),
        };
        throw new OnlineMetadataException(provider.Id, failure, $"{provider.Name} {text} (HTTP {(int)status}).");
    }

    private async Task<byte[]> ReadBoundedAsync(MetadataProviderInfo provider, HttpResponseMessage response, long limit, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > limit)
        {
            throw TooLarge(provider);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.RequestTimeout);
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                if (buffer.Length + read > limit)
                {
                    throw TooLarge(provider);
                }

                await buffer.WriteAsync(chunk.AsMemory(0, read), timeout.Token);
            }

            return buffer.ToArray();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new OnlineMetadataException(provider.Id, MetadataFailure.Unavailable, $"{provider.Name} did not respond in time.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new OnlineMetadataException(provider.Id, MetadataFailure.Unavailable, $"{provider.Name} could not be reached.");
        }
    }

    private static OnlineMetadataException TooLarge(MetadataProviderInfo provider) =>
        new(provider.Id, MetadataFailure.TooLarge, $"{provider.Name} returned a response that is too large.");

    private static void EnsureAllowed(MetadataProviderInfo provider, EgressPolicy policy, Uri uri, bool image)
    {
        if (!policy.Allows(provider.Id))
        {
            throw new OnlineMetadataException(provider.Id, MetadataFailure.Disabled, $"{provider.Name} is not enabled.");
        }

        if (!(image ? policy.AllowsImage(provider, uri) : policy.AllowsApi(provider, uri)))
        {
            throw new OnlineMetadataException(provider.Id, MetadataFailure.Blocked, $"A request to a host not allowed for {provider.Name} was blocked.");
        }
    }

    private static bool IsRedirect(HttpStatusCode status) =>
        status is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;
}

internal sealed class SkipRestore(BusySkip? previous) : IDisposable
{
    public void Dispose() => MetadataHttpClient.RestoreSkip(previous);
}

internal sealed class BusySkip(IEnumerable<string> exempt)
{
    private readonly ConcurrentDictionary<string, bool> started = new(exempt.Select(id => KeyValuePair.Create(id, true)), StringComparer.Ordinal);

    public bool MaySkip(string provider) => !started.ContainsKey(provider);

    public void Started(string provider) => started.TryAdd(provider, true);
}
