using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Metadata.Online;

namespace Opdsy.Server.Admin.OnlineMetadata;

public sealed record ProviderOutcome(string Provider, string Status, int Count, string? Message);

public sealed record MetadataSearchResult(IReadOnlyList<ScoredCandidate> Candidates, IReadOnlyList<ProviderOutcome> Providers);

public sealed record MetadataSearchOptions(bool SkipBusy = false, string? Pinned = null);

public sealed record ProviderTestResult(string Provider, bool Ok, string Status, string? Message, long ElapsedMs);

public static class ProviderOutcomeStatus
{
    public const string Ok = "ok";
    public const string Skipped = "skipped";
    public const string Failed = "failed";
}

public sealed partial class OnlineMetadataClient
{
    public const string HttpClientName = "opdsy-metadata";
    public const string UserAgent = "OPDSy-Server/2.0 (+https://github.com/BinaryMeadow/opdsy-server)";

    private readonly IHttpClientFactory clients;
    private readonly OnlineMetadataSettingsService settings;
    private readonly MetadataProviderRegistry registry;
    private readonly TimeProvider time;
    private readonly ILogger<OnlineMetadataClient> logger;

    public OnlineMetadataClient(
        IHttpClientFactory clients,
        MetadataCacheStore store,
        OnlineMetadataSettingsService settings,
        MetadataProviderRegistry registry,
        TimeProvider time,
        IOptions<OnlineMetadataOptions> options,
        ILogger<OnlineMetadataClient> logger,
        MetadataHttpOptions? httpOptions = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        this.clients = clients;
        this.settings = settings;
        this.registry = registry;
        this.time = time;
        this.logger = logger;
        var configured = httpOptions ?? new MetadataHttpOptions();
        configured = configured with { RequestTimeout = options.Value.RequestTimeout, CacheDuration = options.Value.CacheDuration };
        Cache = new MetadataResponseCache(store, time);
        Http = new MetadataHttpClient(() => this.clients.CreateClient(HttpClientName), Cache, new ProviderThrottle(time), time, configured);
    }

    public MetadataHttpClient Http { get; }

    public MetadataResponseCache Cache { get; }

    public MetadataProviderRegistry Registry => registry;

    public async Task<MetadataSearchResult> SearchAsync(MetadataQuery query, IReadOnlyCollection<string>? only, CancellationToken cancellationToken, MetadataSearchOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(query);
        var snapshot = await settings.GetAsync(cancellationToken);
        var policy = Policy(snapshot);
        var outcomes = new List<ProviderOutcome>();
        var eligible = new List<IMetadataProvider>();
        foreach (var provider in registry.All.Where(p => only is null || only.Count == 0 || only.Contains(p.Info.Id)))
        {
            var skip = SkipReason(provider.Info, snapshot, query);
            if (skip is not null)
            {
                outcomes.Add(new ProviderOutcome(provider.Info.Id, ProviderOutcomeStatus.Skipped, 0, skip));
                continue;
            }

            eligible.Add(provider);
        }

        var candidates = new List<MetadataCandidate>();
        var busy = new List<(IMetadataProvider Provider, string Message)>();
        using (options?.SkipBusy == true ? MetadataHttpClient.SkipBusyProviders(options.Pinned is { } pinned ? [pinned] : []) : null)
        {
            await CollectAsync(eligible, query, snapshot, policy, candidates, outcomes, busy, cancellationToken);
        }

        var ranked = CandidateScorer.Rank(query, candidates, snapshot.PriorityOf);
        if (busy.Count > 0 && !ranked.Any(c => c.Score >= MetadataLookupService.MinimumSuggestionScore))
        {
            await CollectAsync([.. busy.Select(b => b.Provider)], query, snapshot, policy, candidates, outcomes, null, cancellationToken);
            ranked = CandidateScorer.Rank(query, candidates, snapshot.PriorityOf);
        }
        else
        {
            outcomes.AddRange(busy.Select(b => new ProviderOutcome(b.Provider.Info.Id, ProviderOutcomeStatus.Skipped, 0, b.Message)));
        }

        return new MetadataSearchResult(ranked, [.. outcomes.OrderBy(o => snapshot.PriorityOf(o.Provider))]);
    }

    private async Task CollectAsync(
        IReadOnlyList<IMetadataProvider> providers,
        MetadataQuery query,
        OnlineMetadataSnapshot snapshot,
        EgressPolicy policy,
        List<MetadataCandidate> candidates,
        List<ProviderOutcome> outcomes,
        List<(IMetadataProvider Provider, string Message)>? busy,
        CancellationToken cancellationToken)
    {
        var tasks = providers.Select(p => (Provider: p, Task: p.SearchAsync(query, new ProviderContext(Http, policy, snapshot.ApiKey(p.Info.Id)), cancellationToken))).ToList();
        foreach (var (provider, task) in tasks)
        {
            try
            {
                var found = await task;
                candidates.AddRange(found);
                outcomes.Add(new ProviderOutcome(provider.Info.Id, ProviderOutcomeStatus.Ok, found.Count, null));
            }
            catch (OnlineMetadataException ex) when (ex.Failure == MetadataFailure.Busy && busy is not null)
            {
                busy.Add((provider, ex.Message));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var message = ex is OnlineMetadataException ? ex.Message : $"{provider.Info.Name} returned a response that could not be read.";
                LogProviderFailed(logger, provider.Info.Id, message);
                outcomes.Add(new ProviderOutcome(provider.Info.Id, ProviderOutcomeStatus.Failed, 0, message));
            }
        }
    }

    public async Task<ProviderTestResult?> TestAsync(string providerId, CancellationToken cancellationToken)
    {
        var provider = registry.Find(providerId);
        if (provider is null)
        {
            return null;
        }

        var snapshot = await settings.GetAsync(cancellationToken);
        if (!snapshot.IsActive)
        {
            return new ProviderTestResult(provider.Info.Id, false, "disabled", "Online metadata is turned off.", 0);
        }

        if (!snapshot.Providers[provider.Info.Id].Enabled)
        {
            return new ProviderTestResult(provider.Info.Id, false, "disabled", $"{provider.Info.Name} is not enabled.", 0);
        }

        var started = time.GetTimestamp();
        try
        {
            await provider.TestAsync(new ProviderContext(Http, Policy(snapshot), snapshot.ApiKey(provider.Info.Id)), cancellationToken);
            return new ProviderTestResult(provider.Info.Id, true, ProviderOutcomeStatus.Ok, $"{provider.Info.Name} responded.", Elapsed(started));
        }
        catch (OnlineMetadataException ex)
        {
            return new ProviderTestResult(provider.Info.Id, false, Status(ex.Failure), ex.Message, Elapsed(started));
        }
    }

    public async Task<FetchedImage?> FetchImageAsync(string providerId, Uri uri, CancellationToken cancellationToken)
    {
        var provider = registry.Find(providerId);
        if (provider is null)
        {
            return null;
        }

        var snapshot = await settings.GetAsync(cancellationToken);
        try
        {
            return await Http.GetImageAsync(provider.Info, uri, Policy(snapshot), cancellationToken);
        }
        catch (OnlineMetadataException ex)
        {
            LogProviderFailed(logger, provider.Info.Id, ex.Message);
            return null;
        }
    }

    public async Task<(AuthorCandidate? Author, IReadOnlyList<ProviderOutcome> Providers)> FindAuthorAsync(string name, CancellationToken cancellationToken)
    {
        var snapshot = await settings.GetAsync(cancellationToken);
        var policy = Policy(snapshot);
        var outcomes = new List<ProviderOutcome>();
        AuthorCandidate? best = null;
        foreach (var provider in registry.AuthorProviders.OrderBy(p => snapshot.PriorityOf(p.Info.Id)))
        {
            if (!snapshot.IsActive || !snapshot.IsReady(provider.Info))
            {
                outcomes.Add(new ProviderOutcome(provider.Info.Id, ProviderOutcomeStatus.Skipped, 0, "Not enabled."));
                continue;
            }

            try
            {
                var found = await provider.FindAuthorAsync(name, new ProviderContext(Http, policy, snapshot.ApiKey(provider.Info.Id)), cancellationToken);
                outcomes.Add(new ProviderOutcome(provider.Info.Id, ProviderOutcomeStatus.Ok, found is null ? 0 : 1, null));
                if (found is not null)
                {
                    best = best is null ? found : best with { Biography = best.Biography ?? found.Biography, PhotoUrl = best.PhotoUrl ?? found.PhotoUrl };
                    if (best.Biography is not null && best.PhotoUrl is not null)
                    {
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var message = ex is OnlineMetadataException ? ex.Message : $"{provider.Info.Name} returned a response that could not be read.";
                LogProviderFailed(logger, provider.Info.Id, message);
                outcomes.Add(new ProviderOutcome(provider.Info.Id, ProviderOutcomeStatus.Failed, 0, message));
            }
        }

        return (best, outcomes);
    }

    public static EgressPolicy Policy(OnlineMetadataSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return snapshot.IsActive ? new EgressPolicy(true, snapshot.Providers.Where(p => p.Value.Enabled).Select(p => p.Key)) : EgressPolicy.Disabled;
    }

    private static string? SkipReason(MetadataProviderInfo info, OnlineMetadataSnapshot snapshot, MetadataQuery query)
    {
        if (!snapshot.IsActive || !snapshot.Providers[info.Id].Enabled)
        {
            return "Not enabled.";
        }

        if (info.RequiresApiKey && snapshot.ApiKey(info.Id) is null)
        {
            return "An API key is required.";
        }

        if (!info.Supports(query.MediaKind))
        {
            return "Does not cover this kind of publication.";
        }

        var usable = Can(query.Isbn is not null, ProviderCapabilities.IsbnLookup)
            || Can(query.Asin is not null, ProviderCapabilities.AsinLookup)
            || Can(query.HasSearchTerms, ProviderCapabilities.TitleSearch);
        return usable ? null : "Needs an identifier this publication does not have.";

        bool Can(bool available, ProviderCapabilities capability) => available && info.Supports(capability);
    }

    private static string Status(MetadataFailure failure) => failure switch
    {
        MetadataFailure.Disabled => "disabled",
        MetadataFailure.MissingApiKey => "missing-api-key",
        MetadataFailure.Unauthorised => "unauthorised",
        MetadataFailure.RateLimited => "rate-limited",
        MetadataFailure.Unavailable => "unavailable",
        MetadataFailure.Blocked => "blocked",
        MetadataFailure.Busy => "busy",
        _ => "invalid-response",
    };

    private long Elapsed(long started) => (long)time.GetElapsedTime(started).TotalMilliseconds;

    [LoggerMessage(Level = LogLevel.Information, Message = "Online metadata provider {Provider} failed: {Reason}")]
    private static partial void LogProviderFailed(ILogger logger, string provider, string reason);
}
