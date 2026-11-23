using System.ComponentModel.DataAnnotations;

namespace Opdsy.Server.Admin.Maintenance;

public sealed class HousekeepingOptions
{
    public const string SectionName = "Opdsy:Housekeeping";

    [Range(typeof(TimeSpan), "7.00:00:00", "3650.00:00:00", ErrorMessage = "Opdsy:Housekeeping:AuditRetention must be between 7 days and 3650 days.")]
    public TimeSpan AuditRetention { get; set; } = TimeSpan.FromDays(365);
}
