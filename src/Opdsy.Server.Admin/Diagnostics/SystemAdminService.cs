using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opdsy.Server.Admin.Settings;
using Opdsy.Server.Admin.Updates;
using Opdsy.Server.Auth;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Admin.Diagnostics;

public sealed class ServerClock(TimeProvider time)
{
    public DateTimeOffset StartedAt { get; } = time.GetUtcNow();
}

public sealed class SystemAdminService(
    OpdsyDbContext db,
    LibraryCatalogue catalogue,
    IOptions<LibraryOptions> library,
    IOptions<SecurityOptions> security,
    IOptions<UpdateOptions> updates,
    AdminSettingsStore settings,
    UpdateChecker checker,
    ServerClock clock,
    TimeProvider time)
{
    public async Task<HealthReport> HealthAsync(CancellationToken cancellationToken)
    {
        var database = await db.Database.CanConnectAsync(cancellationToken);
        var ids = catalogue.ConfiguredLibraryIds;
        var names = database
            ? await db.Libraries.AsNoTracking().Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Name, cancellationToken)
            : [];
        var libraries = ids.Order().Select(id =>
        {
            var root = catalogue.RootPathOf(id) ?? string.Empty;
            return new LibraryHealth(id, names.GetValueOrDefault(id) ?? string.Empty, root, Directory.Exists(root));
        }).ToList();
        var disk = Disk(library.Value.ConfigDirectory);
        var healthy = database && libraries.All(l => l.Mounted);
        var now = time.GetUtcNow();
        return new HealthReport(healthy ? "healthy" : "degraded", database, libraries, disk, checker.CurrentVersion, clock.StartedAt, (long)(now - clock.StartedAt).TotalSeconds);
    }

    public async Task<SettingsView> SettingsAsync(CancellationToken cancellationToken)
    {
        var options = library.Value;
        return new SettingsView(
            await checker.IsEnabledAsync(cancellationToken),
            updates.Value.Enabled,
            security.Value.AllowInsecureLocalHttp,
            options.Scanning.WatcherEnabled,
            options.Scanning.ReconciliationInterval.ToString("c", System.Globalization.CultureInfo.InvariantCulture),
            options.Scanning.MissingGracePeriod.ToString("c", System.Globalization.CultureInfo.InvariantCulture),
            options.ConfigDirectory,
            options.BooksDirectory);
    }

    public async Task<SettingsView> UpdateSettingsAsync(SettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.UpdateChecks is { } enabled)
        {
            await settings.SetBooleanAsync(AdminSettingsStore.UpdateChecksKey, enabled, cancellationToken);
            checker.Forget();
        }

        return await SettingsAsync(cancellationToken);
    }

    private static DiskHealth Disk(string path)
    {
        try
        {
            var drive = new DriveInfo(Path.GetFullPath(path));
            return new DiskHealth(path, drive.AvailableFreeSpace, drive.TotalSize);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return new DiskHealth(path, null, null);
        }
    }
}
