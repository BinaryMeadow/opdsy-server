using System.ComponentModel.DataAnnotations;

namespace Opdsy.Server.Admin.OnlineMetadata;

public sealed class OnlineMetadataOptions
{
    public const string SectionName = "Opdsy:Metadata";

    public bool AllowOnline { get; set; } = true;

    [Range(typeof(TimeSpan), "00:00:01", "00:02:00")]
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(15);

    [Range(typeof(TimeSpan), "00:00:00", "90.00:00:00")]
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromDays(7);

    [RegularExpression("^[A-Za-z]{2,3}([-_][A-Za-z0-9]{2,8})*$")]
    public string? DefaultLanguage { get; set; } = "en";

    public Dictionary<string, MetadataProviderOptions> Providers { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? ConfiguredKey(string providerId) =>
        Providers.FirstOrDefault(p => string.Equals(p.Key, providerId, StringComparison.OrdinalIgnoreCase)).Value?.ApiKey is { } key && !string.IsNullOrWhiteSpace(key)
            ? key.Trim()
            : null;
}

public sealed class MetadataProviderOptions
{
    public string? ApiKey { get; set; }
}
