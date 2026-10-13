using System.ComponentModel.DataAnnotations;

namespace Opdsy.Server.Opds;

public sealed class OpdsOptions
{
    public const string SectionName = "Opdsy:Opds";

    [Range(1, 500)]
    public int PageSize { get; set; } = 50;

    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Title { get; set; } = "OPDSy Server";

    [Range(typeof(TimeSpan), "00:00:00", "1.00:00:00")]
    public TimeSpan ProgressionClockSkew { get; set; } = TimeSpan.FromMinutes(10);
}
