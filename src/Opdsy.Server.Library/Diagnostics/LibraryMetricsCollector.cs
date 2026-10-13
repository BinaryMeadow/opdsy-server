using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Library.Diagnostics;

public sealed partial class LibraryMetricsCollector(
    ScanCoordinator coordinator,
    LibraryCatalogue catalogue,
    LibraryMetrics metrics,
    IServiceScopeFactory scopes,
    ILogger<LibraryMetricsCollector> logger) : BackgroundService
{
    private readonly Channel<ScanResult> results = Channel.CreateUnbounded<ScanResult>(new UnboundedChannelOptions { SingleReader = true });

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        coordinator.ScanCompleted += OnScanCompleted;
        return base.StartAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        coordinator.ScanCompleted -= OnScanCompleted;
        await base.StopAsync(cancellationToken);
    }

    public async Task RefreshAsync(ScanResult? result, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        if (result is not null)
        {
            TimeSpan? duration = null;
            if (result.ScanId is { } scanId
                && await db.LibraryScans.AsNoTracking().FirstOrDefaultAsync(s => s.Id == scanId, cancellationToken) is { CompletedAt: { } completed } scan)
            {
                duration = completed - scan.StartedAt;
            }

            metrics.RecordScan(NameOf(result.LibraryId), result, duration);
        }

        var ids = catalogue.ConfiguredLibraryIds;
        var files = await db.LibraryFiles.AsNoTracking().Where(f => ids.Contains(f.LibraryId))
            .GroupBy(f => f.LibraryId)
            .Select(g => new { LibraryId = g.Key, Files = g.LongCount(), Missing = g.LongCount(f => f.IsMissing) })
            .ToListAsync(cancellationToken);
        var publications = await db.LibraryFiles.AsNoTracking().Where(f => ids.Contains(f.LibraryId) && !f.IsMissing && f.PublicationId != null)
            .Select(f => new { f.LibraryId, f.PublicationId }).Distinct()
            .GroupBy(f => f.LibraryId).Select(g => new { LibraryId = g.Key, Count = g.LongCount() })
            .ToListAsync(cancellationToken);
        var names = new List<string>();
        foreach (var id in ids)
        {
            var name = NameOf(id);
            names.Add(name);
            var row = files.FirstOrDefault(f => f.LibraryId == id);
            metrics.SetLibrarySize(name, new LibrarySize(publications.FirstOrDefault(p => p.LibraryId == id)?.Count ?? 0, row?.Files ?? 0, row?.Missing ?? 0));
        }

        metrics.RemoveLibrariesExcept(names);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var result in results.Reader.ReadAllAsync(stoppingToken))
            {
                await RefreshSafelyAsync(result, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            results.Writer.TryComplete();
        }
    }

    private async Task RefreshSafelyAsync(ScanResult result, CancellationToken stoppingToken)
    {
        try
        {
            await RefreshAsync(result, stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogRefreshFailed(ex);
        }
    }

    private void OnScanCompleted(object? sender, ScanResult result) => results.Writer.TryWrite(result);

    private string NameOf(int libraryId) => catalogue.DefinitionOf(libraryId)?.Name.Trim() ?? libraryId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Library metrics could not be refreshed")]
    private partial void LogRefreshFailed(Exception exception);
}
