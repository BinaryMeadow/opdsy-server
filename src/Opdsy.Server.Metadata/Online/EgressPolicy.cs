namespace Opdsy.Server.Metadata.Online;

public sealed class EgressPolicy
{
    private readonly HashSet<string> providers;

    public EgressPolicy(bool enabled, IEnumerable<string> enabledProviders)
    {
        ArgumentNullException.ThrowIfNull(enabledProviders);
        Enabled = enabled;
        providers = new HashSet<string>(enabledProviders, StringComparer.Ordinal);
    }

    public static EgressPolicy Disabled { get; } = new(false, []);

    public bool Enabled { get; }

    public IReadOnlyCollection<string> Providers => providers;

    public bool Allows(string providerId) => Enabled && providers.Contains(providerId);

    public static bool IsSafeUri(Uri uri) =>
        uri is { IsAbsoluteUri: true }
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort
        && string.IsNullOrEmpty(uri.UserInfo)
        && uri.HostNameType == UriHostNameType.Dns;

    public bool AllowsApi(MetadataProviderInfo provider, Uri uri)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(uri);
        return Allows(provider.Id) && IsSafeUri(uri) && provider.IsApiHost(uri.Host);
    }

    public bool AllowsImage(MetadataProviderInfo provider, Uri uri)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(uri);
        return Allows(provider.Id) && IsSafeUri(uri) && provider.IsImageHost(uri.Host);
    }
}

public enum MetadataFailure
{
    Disabled,
    Blocked,
    MissingApiKey,
    Unauthorised,
    RateLimited,
    Unavailable,
    TooLarge,
    InvalidResponse,
    Busy,
}

public sealed class OnlineMetadataException : Exception
{
    public OnlineMetadataException()
    {
    }

    public OnlineMetadataException(string message)
        : base(message)
    {
    }

    public OnlineMetadataException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public OnlineMetadataException(string provider, MetadataFailure failure, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Provider = provider;
        Failure = failure;
    }

    public string? Provider { get; }

    public MetadataFailure Failure { get; } = MetadataFailure.InvalidResponse;
}

public sealed record MetadataRequest(Uri Uri, string CacheKey)
{
    public string? JsonBody { get; init; }
    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();
    public bool AllowNotFound { get; init; } = true;
    public Func<System.Text.Json.JsonElement, bool>? IsCacheable { get; init; }
}

public sealed record FetchedImage(byte[] Data, string MediaType);
