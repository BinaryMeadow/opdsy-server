using System.ComponentModel.DataAnnotations;

namespace Opdsy.Server.Admin.Backups;

public sealed class BackupOptions
{
    public const string SectionName = "Opdsy:Backup";
    public const string DefaultDirectoryName = "backups";

    public bool Enabled { get; set; } = true;

    [Range(1, 365, ErrorMessage = "Opdsy:Backup:Retention must be between 1 and 365.")]
    public int Retention { get; set; } = 7;

    [Range(typeof(TimeSpan), "01:00:00", "30.00:00:00", ErrorMessage = "Opdsy:Backup:Interval must be between 1 hour and 30 days.")]
    public TimeSpan Interval { get; set; } = TimeSpan.FromDays(1);

    public string? Directory { get; set; }
}
