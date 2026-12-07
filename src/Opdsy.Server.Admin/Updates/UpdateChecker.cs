using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opdsy.Server.Admin.Settings;

namespace Opdsy.Server.Admin.Updates;

public sealed record UpdateStatus(
    bool Enabled,
    bool ConfigurationAllows,
    string CurrentVersion,
    string? LatestVersion,
    bool UpdateAvailable,
    string? UpgradeCommand,
    string? ReleaseUrl,
    DateTimeOffset? CheckedAt,
    bool CheckFailed);

internal sealed record GitHubRelease(
    [property: JsonPropertyName("tag_name")] string? TagName,
    [property: JsonPropertyName("html_url")] string? HtmlUrl,
    [property: JsonPropertyName("draft")] bool Draft,
    [property: JsonPropertyName("prerelease")] bool Prerelease,
    [property: JsonPropertyName("tags")] IReadOnlyList<string>? Tags);

internal sealed record RegistryToken(
    [property: JsonPropertyName("token")] string? Token,
    [property: JsonPropertyName("access_token")] string? AccessToken);

public sealed partial class UpdateChecker(
    IHttpClientFactory clients,
    IOptions<UpdateOptions> options,
    AdminSettingsStore settings,
    TimeProvider time,
    ILogger<UpdateChecker> logger) : IDisposable
{
    public const string HttpClientName = "opdsy-updates";
    private static readonly string[] TokenParameters = ["service", "scope"];
    private readonly SemaphoreSlim gate = new(1, 1);
    private UpdateStatus? cached;

    public string CurrentVersion => options.Value.CurrentVersion ?? AssemblyVersion();

    public async Task<bool> IsEnabledAsync(CancellationToken cancellationToken) =>
        options.Value.Enabled && (await settings.GetBooleanAsync(AdminSettingsStore.UpdateChecksKey, cancellationToken) ?? true);

    public async Task<UpdateStatus> GetAsync(bool force, CancellationToken cancellationToken)
    {
        if (!await IsEnabledAsync(cancellationToken))
        {
            return new UpdateStatus(false, options.Value.Enabled, CurrentVersion, null, false, null, null, null, false);
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            var now = time.GetUtcNow();
            if (!force && cached?.CheckedAt is { } at && now - at < options.Value.CheckInterval)
            {
                return cached;
            }

            cached = await CheckAsync(now, cancellationToken);
            return cached;
        }
        finally
        {
            gate.Release();
        }
    }

    public void Forget() => cached = null;

    public void Dispose() => gate.Dispose();

    internal static bool IsNewer(string latest, string current) =>
        Version.TryParse(Normalise(latest), out var l) && Version.TryParse(Normalise(current), out var c) && l > c;

    internal static string Normalise(string version)
    {
        var trimmed = version.TrimStart('v', 'V');
        var end = trimmed.IndexOfAny(['-', '+']);
        return end < 0 ? trimmed : trimmed[..end];
    }

    private async Task<UpdateStatus> CheckAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            var client = clients.CreateClient(HttpClientName);
            var feed = await ReadFeedAsync(client, options.Value.FeedUrl, cancellationToken);
            var tag = feed is null ? null : feed.Tags is null ? feed is { Draft: false, Prerelease: false } ? feed.TagName : null : LatestRelease(feed.Tags);
            var available = tag is not null && IsNewer(tag, CurrentVersion);
            var command = available ? $"docker pull {options.Value.Image}:{Normalise(tag!)}" : null;
            return new UpdateStatus(true, true, CurrentVersion, tag is null ? null : Normalise(tag), available, command, available ? feed!.HtmlUrl : null, now, false);
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogCheckFailed(ex.Message);
            return new UpdateStatus(true, true, CurrentVersion, null, false, null, null, now, true);
        }
    }

    internal static string? LatestRelease(IEnumerable<string> tags) =>
        tags.Where(t => !t.Contains('-', StringComparison.Ordinal) && !t.Contains('+', StringComparison.Ordinal))
            .Select(t => (Tag: t, Version: Version.TryParse(t.TrimStart('v', 'V'), out var v) && v.Build >= 0 && v.Revision < 0 ? v : null))
            .Where(t => t.Version is not null)
            .MaxBy(t => t.Version)
            .Tag;

    private static async Task<GitHubRelease?> ReadFeedAsync(HttpClient client, Uri feedUrl, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(feedUrl, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized && response.Headers.WwwAuthenticate.FirstOrDefault(h => h.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)) is { } challenge)
        {
            var token = await AnonymousTokenAsync(client, challenge, cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Get, feedUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var authorised = await client.SendAsync(request, cancellationToken);
            authorised.EnsureSuccessStatusCode();
            return await authorised.Content.ReadFromJsonAsync<GitHubRelease>(cancellationToken);
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<GitHubRelease>(cancellationToken);
    }

    private static async Task<string> AnonymousTokenAsync(HttpClient client, AuthenticationHeaderValue challenge, CancellationToken cancellationToken)
    {
        var parameters = (challenge.Parameter ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Split('=', 2))
            .Where(p => p.Length == 2)
            .ToDictionary(p => p[0], p => p[1].Trim('"'), StringComparer.OrdinalIgnoreCase);
        if (!parameters.TryGetValue("realm", out var realm) || !Uri.TryCreate(realm, UriKind.Absolute, out var realmUri) || realmUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new HttpRequestException("The release feed asked for an unsupported sign in.");
        }

        var query = string.Join('&', TokenParameters.Where(parameters.ContainsKey).Select(k => $"{k}={Uri.EscapeDataString(parameters[k])}"));
        var tokenUrl = new UriBuilder(realmUri) { Query = query }.Uri;
        var token = await client.GetFromJsonAsync<RegistryToken>(tokenUrl, cancellationToken);
        return token?.Token ?? token?.AccessToken ?? throw new HttpRequestException("The release feed returned no access token.");
    }

    private static string AssemblyVersion()
    {
        var informational = typeof(UpdateChecker).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var plus = informational.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? informational : informational[..plus];
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Update check failed: {Reason}")]
    private partial void LogCheckFailed(string reason);
}
