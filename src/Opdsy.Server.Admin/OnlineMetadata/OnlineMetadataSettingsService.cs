using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Metadata.Online;

namespace Opdsy.Server.Admin.OnlineMetadata;

public sealed record ProviderSnapshot(bool Enabled, string? ApiKey, string? ApiKeySource);

public sealed record OnlineMetadataSnapshot(
    bool AllowedByConfiguration,
    bool Enabled,
    IReadOnlyDictionary<string, ProviderSnapshot> Providers,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Preferences,
    bool AutoFillEnabled,
    double AutoFillThreshold,
    bool CheckNewEnabled = true,
    IReadOnlyList<string>? Priority = null,
    bool FastScanEnabled = true)
{
    public bool IsActive => AllowedByConfiguration && Enabled;

    public bool IsReady(MetadataProviderInfo provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return Providers.TryGetValue(provider.Id, out var p) && p.Enabled && (!provider.RequiresApiKey || p.ApiKey is not null);
    }

    public string? ApiKey(string providerId) => Providers.TryGetValue(providerId, out var p) ? p.ApiKey : null;

    public IReadOnlyList<string> ProviderOrder => Priority ?? MetadataProviderIds.All;

    public IReadOnlyList<string> Preference(string field) =>
        Preferences.TryGetValue(field, out var order) ? order
        : Priority is { } priority ? MetadataPreferences.Complete(priority, field)
        : MetadataPreferences.Defaults[field];

    public int PriorityOf(string providerId)
    {
        var index = ProviderOrder.ToList().IndexOf(providerId);
        return index < 0 ? int.MaxValue : index;
    }
}

public sealed record ProviderSettingsView(
    string Id,
    string Name,
    bool Enabled,
    bool Ready,
    bool RequiresApiKey,
    bool AcceptsApiKey,
    bool ApiKeySet,
    string? ApiKeyHint,
    string? ApiKeySource,
    IReadOnlyList<string> MediaKinds,
    IReadOnlyList<string> Capabilities,
    string Attribution,
    Uri TermsUrl);

public sealed record OnlineMetadataSettingsView(
    bool Enabled,
    bool AllowedByConfiguration,
    bool AutoFillEnabled,
    double AutoFillThreshold,
    bool CheckNewEnabled,
    IReadOnlyList<ProviderSettingsView> Providers,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Preferences,
    IReadOnlyList<string> Fields,
    IReadOnlyList<string> Priority,
    bool PriorityCustomised,
    bool FastScanEnabled = true);

public sealed record ProviderSettingsRequest(bool? Enabled, string? ApiKey);

public sealed record OnlineMetadataSettingsRequest(
    bool? Enabled,
    bool? AutoFillEnabled,
    double? AutoFillThreshold,
    IReadOnlyDictionary<string, ProviderSettingsRequest>? Providers,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? Preferences,
    bool? CheckNewEnabled = null,
    IReadOnlyList<string>? Priority = null,
    bool? FastScanEnabled = null);

public static class MetadataPreferences
{
    private const string OL = MetadataProviderIds.OpenLibrary;
    private const string GB = MetadataProviderIds.GoogleBooks;
    private const string CV = MetadataProviderIds.ComicVine;
    private const string AB = MetadataProviderIds.AppleBooks;
    private const string AX = MetadataProviderIds.Audnexus;
    private const string HC = MetadataProviderIds.Hardcover;

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Defaults { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        [MetadataFields.Title] = [HC, OL, GB, AX, CV, AB],
        [MetadataFields.Subtitle] = [HC, OL, GB, AX, CV, AB],
        [MetadataFields.Authors] = [OL, HC, GB, AX, CV, AB],
        [MetadataFields.Description] = [GB, HC, AX, CV, AB, OL],
        [MetadataFields.Publisher] = [GB, OL, AX, CV, HC, AB],
        [MetadataFields.Published] = [OL, GB, HC, AX, CV, AB],
        [MetadataFields.Language] = [GB, OL, AX, HC, AB, CV],
        [MetadataFields.Series] = [HC, AX, CV, OL, GB, AB],
        [MetadataFields.Tags] = [HC, GB, OL, AX, AB, CV],
        [MetadataFields.Rating] = [HC, GB, OL, AB, AX, CV],
        [MetadataFields.Cover] = [OL, HC, AX, CV, AB, GB],
    };

    public static IReadOnlyList<string> Complete(IEnumerable<string> order, string field) =>
        [.. order.Concat(Defaults[field]).Distinct(StringComparer.Ordinal)];
}

public sealed class OnlineMetadataSettingsService(IServiceScopeFactory scopes, IOptions<OnlineMetadataOptions> options, MetadataProviderRegistry registry) : IDisposable
{
    public const string EnabledKey = "metadata.online.enabled";
    public const string PreferencesKey = "metadata.preferences";
    public const string AutoFillKey = "metadata.autofill.enabled";
    public const string ThresholdKey = "metadata.autofill.threshold";
    public const string CheckNewKey = "metadata.suggestions.check-new";
    public const string PriorityKey = "metadata.priority";
    public const string FastScanKey = "metadata.scan.fast";
    public const double DefaultThreshold = 0.85;
    public const double MinThreshold = 0.5;
    public const int MaxApiKeyLength = 512;

    private readonly SemaphoreSlim gate = new(1, 1);
    private OnlineMetadataSnapshot? snapshot;

    public static string ProviderEnabledKey(string id) => $"metadata.provider.{id}.enabled";

    public static string ProviderKeyKey(string id) => $"metadata.provider.{id}.api-key";

    public async Task<OnlineMetadataSnapshot> GetAsync(CancellationToken cancellationToken)
    {
        if (snapshot is { } current)
        {
            return current;
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        var rows = await db.Settings.AsNoTracking().Where(s => s.Key.StartsWith("metadata.")).ToDictionaryAsync(s => s.Key, s => s.Value, StringComparer.Ordinal, cancellationToken);
        var loaded = Build(rows);
        snapshot = loaded;
        return loaded;
    }

    public async Task<OnlineMetadataSettingsView> ViewAsync(CancellationToken cancellationToken) => View(await GetAsync(cancellationToken));

    public async Task<AdminResult<OnlineMetadataSettingsView>> UpdateAsync(OnlineMetadataSettingsRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = Validate(request).ToList();
        if (errors.Count > 0)
        {
            return AdminResult.Fail<OnlineMetadataSettingsView>(StatusCodes.Status400BadRequest, "The online metadata settings are not valid.", errors);
        }

        var changes = new List<string>();
        await gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
            var rows = await db.Settings.Where(s => s.Key.StartsWith("metadata.")).ToDictionaryAsync(s => s.Key, StringComparer.Ordinal, cancellationToken);
            void Set(string key, string? value, string change)
            {
                if (rows.TryGetValue(key, out var row))
                {
                    if (value is null)
                    {
                        db.Settings.Remove(row);
                    }
                    else if (row.Value != value)
                    {
                        row.Value = value;
                    }
                    else
                    {
                        return;
                    }
                }
                else if (value is not null)
                {
                    db.Settings.Add(new Setting { Key = key, Value = value });
                }
                else
                {
                    return;
                }

                changes.Add(change);
            }

            Apply(request, Set);
            await db.SaveChangesAsync(cancellationToken);
            snapshot = null;
            if (changes.Count > 0)
            {
                await scope.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(new AuditEntry(AuditEventTypes.MetadataSettingsChanged, actor, string.Join("; ", changes)), cancellationToken);
            }
        }
        finally
        {
            gate.Release();
        }

        return AdminResult.Ok(await ViewAsync(cancellationToken));
    }

    public void Invalidate() => snapshot = null;

    public void Dispose() => gate.Dispose();

    public static string? Hint(string? key) => key is { Length: >= 12 } ? "****" + key[^4..] : null;

    private static void Apply(OnlineMetadataSettingsRequest request, Action<string, string?, string> set)
    {
        if (request.Enabled is { } enabled)
        {
            set(EnabledKey, Bool(enabled), $"enabled={Bool(enabled)}");
        }

        if (request.AutoFillEnabled is { } autoFill)
        {
            set(AutoFillKey, Bool(autoFill), $"autofill={Bool(autoFill)}");
        }

        if (request.CheckNewEnabled is { } checkNew)
        {
            set(CheckNewKey, Bool(checkNew), $"check-new={Bool(checkNew)}");
        }

        if (request.FastScanEnabled is { } fast)
        {
            set(FastScanKey, Bool(fast), $"fast-scan={Bool(fast)}");
        }

        if (request.AutoFillThreshold is { } threshold)
        {
            var text = Math.Round(threshold, 3).ToString(CultureInfo.InvariantCulture);
            set(ThresholdKey, text, $"threshold={text}");
        }

        foreach (var (id, provider) in request.Providers ?? new Dictionary<string, ProviderSettingsRequest>())
        {
            if (provider.Enabled is { } on)
            {
                set(ProviderEnabledKey(id), Bool(on), $"{id}.enabled={Bool(on)}");
            }

            if (provider.ApiKey is { } key)
            {
                var trimmed = key.Trim();
                set(ProviderKeyKey(id), trimmed.Length == 0 ? null : trimmed, trimmed.Length == 0 ? $"{id}.api-key=cleared" : $"{id}.api-key=set");
            }
        }

        ApplyOrdering(request, set);
    }

    private static void ApplyOrdering(OnlineMetadataSettingsRequest request, Action<string, string?, string> set)
    {
        if (request.Priority is { } priority)
        {
            var text = priority.Count == 0 ? null : string.Join(',', priority);
            set(PriorityKey, text, $"priority={text ?? "default"}");
        }

        if (request.Preferences is { } preferences)
        {
            var normalised = preferences.Where(p => p.Value.Count > 0).ToDictionary(p => p.Key, p => p.Value.Distinct(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
            set(PreferencesKey, normalised.Count == 0 ? null : JsonSerializer.Serialize(normalised, OnlineMetadataJsonContext.Default.DictionaryStringListString), "preferences");
        }
    }

    private IEnumerable<string> Validate(OnlineMetadataSettingsRequest request)
    {
        if (request.AutoFillThreshold is { } threshold && (double.IsNaN(threshold) || threshold < MinThreshold || threshold > 1))
        {
            yield return $"The auto-fill threshold must be between {MinThreshold.ToString(CultureInfo.InvariantCulture)} and 1.";
        }

        if (request.Priority is { } priority && (priority.Count > MetadataProviderIds.All.Count || priority.Distinct(StringComparer.Ordinal).Count() != priority.Count || priority.Any(p => registry.Find(p) is null)))
        {
            yield return "The provider priority contains an unknown or repeated provider.";
        }

        foreach (var error in ValidateProviders(request).Concat(ValidatePreferences(request)))
        {
            yield return error;
        }
    }

    private IEnumerable<string> ValidateProviders(OnlineMetadataSettingsRequest request)
    {
        foreach (var (id, provider) in request.Providers ?? new Dictionary<string, ProviderSettingsRequest>())
        {
            var info = registry.Find(id)?.Info;
            if (info is null || provider is null)
            {
                yield return $"Unknown provider '{Truncate(id)}'.";
                continue;
            }

            if (provider.ApiKey is { } key && (key.Length > MaxApiKeyLength || key.Any(char.IsControl)))
            {
                yield return $"The API key for {info.Name} is not valid.";
            }
            else if (provider.ApiKey is { Length: > 0 } && !info.AcceptsApiKey)
            {
                yield return $"{info.Name} does not use an API key.";
            }
        }
    }

    private IEnumerable<string> ValidatePreferences(OnlineMetadataSettingsRequest request)
    {
        foreach (var (field, order) in request.Preferences ?? new Dictionary<string, IReadOnlyList<string>>())
        {
            if (!MetadataFields.IsKnown(field))
            {
                yield return $"Unknown metadata field '{Truncate(field)}'.";
            }
            else if (order is null || order.Count > MetadataProviderIds.All.Count || order.Any(p => registry.Find(p) is null))
            {
                yield return $"The provider order for '{field}' contains an unknown provider.";
            }
        }
    }

    private OnlineMetadataSnapshot Build(Dictionary<string, string> rows)
    {
        var configured = options.Value;
        var providers = new Dictionary<string, ProviderSnapshot>(StringComparer.Ordinal);
        foreach (var provider in registry.All)
        {
            var id = provider.Info.Id;
            var fromConfig = provider.Info.AcceptsApiKey ? configured.ConfiguredKey(id) : null;
            var stored = provider.Info.AcceptsApiKey ? rows.GetValueOrDefault(ProviderKeyKey(id)) : null;
            var key = fromConfig ?? stored;
            providers[id] = new ProviderSnapshot(ReadBool(rows, ProviderEnabledKey(id)) ?? false, key, fromConfig is not null ? "configuration" : stored is not null ? "settings" : null);
        }

        var threshold = double.TryParse(rows.GetValueOrDefault(ThresholdKey), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) && parsed is >= MinThreshold and <= 1 ? parsed : DefaultThreshold;
        return new OnlineMetadataSnapshot(configured.AllowOnline, ReadBool(rows, EnabledKey) ?? false, providers, ReadPreferences(rows.GetValueOrDefault(PreferencesKey)), ReadBool(rows, AutoFillKey) ?? false, threshold, ReadBool(rows, CheckNewKey) ?? true, ReadPriority(rows.GetValueOrDefault(PriorityKey)), ReadBool(rows, FastScanKey) ?? true);
    }

    private List<string>? ReadPriority(string? text)
    {
        var known = (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => registry.Find(p) is not null).ToList();
        return known.Count == 0 ? null : [.. known.Concat(MetadataProviderIds.All).Distinct(StringComparer.Ordinal)];
    }

    private Dictionary<string, IReadOnlyList<string>> ReadPreferences(string? json)
    {
        Dictionary<string, List<string>>? stored = null;
        if (json is not null)
        {
            try
            {
                stored = JsonSerializer.Deserialize(json, OnlineMetadataJsonContext.Default.DictionaryStringListString);
            }
            catch (JsonException)
            {
                stored = null;
            }
        }

        var preferences = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var field in MetadataFields.All)
        {
            var known = stored?.GetValueOrDefault(field)?.Where(p => registry.Find(p) is not null).ToList() ?? [];
            if (known.Count > 0)
            {
                preferences[field] = MetadataPreferences.Complete(known, field);
            }
        }

        return preferences;
    }

    private OnlineMetadataSettingsView View(OnlineMetadataSnapshot value) => new(
        value.Enabled,
        value.AllowedByConfiguration,
        value.AutoFillEnabled,
        value.AutoFillThreshold,
        value.CheckNewEnabled,
        [.. registry.All.OrderBy(p => value.PriorityOf(p.Info.Id)).Select(p =>
        {
            var provider = value.Providers[p.Info.Id];
            return new ProviderSettingsView(
                p.Info.Id,
                p.Info.Name,
                provider.Enabled,
                value.IsActive && value.IsReady(p.Info),
                p.Info.RequiresApiKey,
                p.Info.AcceptsApiKey,
                provider.ApiKey is not null,
                Hint(provider.ApiKey),
                provider.ApiKeySource,
                Flags(p.Info.MediaKinds),
                Flags(p.Info.Capabilities),
                p.Info.Attribution,
                p.Info.TermsUrl);
        })],
        MetadataFields.All.ToDictionary(f => f, value.Preference, StringComparer.Ordinal),
        MetadataFields.All,
        [.. value.ProviderOrder.Where(p => registry.Find(p) is not null)],
        value.Priority is not null,
        value.FastScanEnabled);

    private static List<string> Flags<T>(T value) where T : struct, Enum =>
        [.. Enum.GetValues<T>().Where(f => Convert.ToInt64(f, CultureInfo.InvariantCulture) is var n && n != 0 && (n & (n - 1)) == 0 && value.HasFlag(f))
            .Select(f => JsonNamingPolicy.CamelCase.ConvertName(f.ToString()))];

    private static bool? ReadBool(Dictionary<string, string> rows, string key) => bool.TryParse(rows.GetValueOrDefault(key), out var value) ? value : null;

    private static string Bool(bool value) => value ? "true" : "false";

    private static string Truncate(string? value) => value is null ? "" : value.Length > 40 ? value[..40] : value;
}
