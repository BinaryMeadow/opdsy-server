using System.Runtime.Versioning;

namespace Opdsy.Server.Metadata.Pdf;

internal static class PdfiumGate
{
    public static readonly Lock Lock = new();

    [SupportedOSPlatformGuard("windows")]
    [SupportedOSPlatformGuard("linux")]
    [SupportedOSPlatformGuard("macos")]
    public static bool IsSupported => OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();
}
