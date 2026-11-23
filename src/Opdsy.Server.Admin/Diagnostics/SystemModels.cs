namespace Opdsy.Server.Admin.Diagnostics;

public sealed record LibraryHealth(int Id, string Name, string RootPath, bool Mounted);

public sealed record DiskHealth(string Path, long? FreeBytes, long? TotalBytes);

public sealed record HealthReport(string Status, bool Database, IReadOnlyList<LibraryHealth> Libraries, DiskHealth Disk, string Version, DateTimeOffset StartedAt, long UptimeSeconds);

public sealed record SettingsView(
    bool UpdateChecks,
    bool UpdateChecksConfigured,
    bool AllowInsecureLocalHttp,
    bool WatcherEnabled,
    string ReconciliationInterval,
    string MissingGracePeriod,
    string ConfigDirectory,
    string BooksDirectory,
    bool WebLibrary,
    bool WebLibraryConfigured,
    bool WatcherDefault,
    string ReconciliationDefault,
    string IncomingInterval,
    string IncomingDefault);

public sealed record SettingsRequest(bool? UpdateChecks, bool? WebLibrary = null, bool? WatcherEnabled = null, string? ReconciliationInterval = null, string? IncomingInterval = null);
