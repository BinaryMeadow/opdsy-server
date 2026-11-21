using System.ComponentModel.DataAnnotations;

namespace Opdsy.Server.Admin.Uploads;

public sealed class UploadOptions
{
    public const string SectionName = "Opdsy:Uploads";

    [Range(1, 1_048_576, ErrorMessage = "Opdsy:Uploads:MaxFileMegabytes must be between 1 and 1048576.")]
    public int MaxFileMegabytes { get; set; } = 1024;

    [Range(1, 500, ErrorMessage = "Opdsy:Uploads:MaxFiles must be between 1 and 500.")]
    public int MaxFiles { get; set; } = 50;

    public long MaxFileBytes => MaxFileMegabytes * 1024L * 1024L;
}
