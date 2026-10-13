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
    [property: JsonPropertyName("prerelease")] bool Prerelease);

public sealed partial class UpdateChecker(
    IHttpClientFactory clients,
    IOptions<UpdateOptions> options,
    AdminSettingsStore settings,
    TimeProvider time,
    ILogger<UpdateChecker> logger) : IDisposable
{
    public const string HttpClientName = "opdsy-updates";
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

    private static string Normalise(string version)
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
            var release = await client.GetFromJsonAsync<GitHubRelease>(options.Value.FeedUrl, cancellationToken);
            var tag = release is { Draft: false, Prerelease: false } ? release.TagName : null;
            var available = tag is not null && IsNewer(tag, CurrentVersion);
            var command = available ? $"docker pull {options.Value.Image}:{Normalise(tag!)}" : null;
            return new UpdateStatus(true, true, CurrentVersion, tag is null ? null : Normalise(tag), available, command, available ? release!.HtmlUrl : null, now, false);
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogCheckFailed(ex.Message);
            return new UpdateStatus(true, true, CurrentVersion, null, false, null, null, now, true);
        }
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
