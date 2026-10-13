using System.ComponentModel.DataAnnotations;

namespace Opdsy.Server.Host;

public sealed class ServerOptions
{
    public const string SectionName = "Opdsy";

    [Range(1, 65535, ErrorMessage = "Opdsy:Port must be between 1 and 65535.")]
    public int Port { get; set; } = 8080;

    [Required(ErrorMessage = "Opdsy:ConfigDirectory is required.")]
    public string ConfigDirectory { get; set; } = "/config";

    [Required(ErrorMessage = "Opdsy:BooksDirectory is required.")]
    public string BooksDirectory { get; set; } = "/books";

    public string? AdminUiDirectory { get; set; }

    public bool ApiReference { get; set; } = true;
}
