using System.ComponentModel.DataAnnotations;

namespace Opdsy.Server.Admin.Updates;

public sealed class UpdateOptions
{
    public const string SectionName = "Opdsy:Updates";
    public const string DefaultFeedUrl = "https://api.github.com/repos/BinaryMeadow/opdsy-server/releases/latest";
    public const string DefaultImage = "ghcr.io/binarymeadow/opdsy-server";

    public bool Enabled { get; set; } = true;

    [Required]
    public Uri FeedUrl { get; set; } = new(DefaultFeedUrl);

    [Required]
    public string Image { get; set; } = DefaultImage;

    [Range(typeof(TimeSpan), "00:05:00", "30.00:00:00")]
    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromHours(24);

    public string? CurrentVersion { get; set; }
}
