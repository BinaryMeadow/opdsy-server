using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Admin.Settings;
using Opdsy.Server.Admin.Updates;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;
using Opdsy.Server.Auth.WebLibrary;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Admin.Diagnostics;

public sealed class ServerClock(TimeProvider time) : IHostedService
{
    public DateTimeOffset StartedAt { get; } = time.GetUtcNow();

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed class SystemAdminService(
    OpdsyDbContext db,
    LibraryCatalogue catalogue,
    IOptions<LibraryOptions> library,
    IOptions<SecurityOptions> security,
    IOptions<UpdateOptions> updates,
    AdminSettingsStore settings,
    UpdateChecker checker,
    WebLibraryState webLibrary,
    ScanSchedule schedule,
    IAuditLog audit,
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
        var web = await webLibrary.StatusAsync(cancellationToken);
        var scan = await schedule.LoadAsync(cancellationToken);
        return new SettingsView(
            await checker.IsEnabledAsync(cancellationToken),
            updates.Value.Enabled,
            security.Value.AllowInsecureLocalHttp,
            scan.WatcherEnabled,
            ScanSchedule.Format(scan.ReconciliationInterval),
            options.Scanning.MissingGracePeriod.ToString("c", System.Globalization.CultureInfo.InvariantCulture),
            options.ConfigDirectory,
            options.BooksDirectory,
            web.Setting,
            web.Configured,
            options.Scanning.WatcherEnabled,
            ScanSchedule.Format(options.Scanning.ReconciliationInterval),
            ScanSchedule.Format(scan.IncomingInterval),
            ScanSchedule.Format(options.Scanning.IncomingInterval));
    }

    public async Task<AdminResult<SettingsView>> UpdateSettingsAsync(SettingsRequest request, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ReconciliationInterval is { } text && !ScanSchedule.TryParse(text, out _))
        {
            return AdminResult.Fail<SettingsView>(
                StatusCodes.Status400BadRequest,
                "The settings are not valid.",
                ["The full rescan interval must be between 15 minutes and 30 days, or never."]);
        }

        if (request.IncomingInterval is { } incoming && !ScanSchedule.TryParseIncoming(incoming, out _))
        {
            return AdminResult.Fail<SettingsView>(
                StatusCodes.Status400BadRequest,
                "The settings are not valid.",
                ["The incoming folder interval must be between 5 seconds and 1 day."]);
        }

        var changes = new List<string>();
        if (request.UpdateChecks is { } enabled)
        {
            await settings.SetBooleanAsync(AdminSettingsStore.UpdateChecksKey, enabled, cancellationToken);
            checker.Forget();
            changes.Add($"update checks {(enabled ? "on" : "off")}");
        }

        if (request.WebLibrary is { } web)
        {
            await webLibrary.SetAsync(web, cancellationToken);
            changes.Add($"web library {(web ? "on" : "off")}");
        }

        if (request.WatcherEnabled is not null || request.ReconciliationInterval is not null || request.IncomingInterval is not null)
        {
            var scan = await schedule.UpdateAsync(request.WatcherEnabled, request.ReconciliationInterval, cancellationToken, request.IncomingInterval);
            changes.Add($"folder watcher {(scan.WatcherEnabled ? "on" : "off")}, full rescan {ScanSchedule.Format(scan.ReconciliationInterval)}, incoming folder check {ScanSchedule.Format(scan.IncomingInterval)}");
        }

        if (changes.Count > 0)
        {
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.SettingsChanged, actor, "Changed settings: " + string.Join("; ", changes) + "."), cancellationToken);
        }

        return AdminResult.Ok(await SettingsAsync(cancellationToken));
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
