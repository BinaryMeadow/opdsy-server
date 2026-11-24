using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Admin.Transfer;

public sealed partial class PendingTransferService(
    ScanCoordinator coordinator,
    PendingTransferStore store,
    IServiceScopeFactory scopes,
    ILogger<PendingTransferService> logger) : BackgroundService
{
    private readonly Channel<int> signals = Channel.CreateBounded<int>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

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

    public async Task<ApplyOutcome?> ApplyPendingAsync(CancellationToken cancellationToken)
    {
        ApplyOutcome? outcome = null;
        await store.ProcessAsync(
            async pending =>
            {
                await using var scope = scopes.CreateAsyncScope();
                outcome = await scope.ServiceProvider.GetRequiredService<TransferApplier>().ApplyAsync(pending, cancellationToken);
                return outcome.Remaining;
            },
            cancellationToken);
        if (outcome is { } applied && (applied.Metadata > 0 || applied.Progress > 0 || applied.Favourites > 0 || applied.Annotations > 0))
        {
            LogApplied(applied.Metadata, applied.Progress, applied.Favourites, applied.Annotations, applied.Remaining.Count);
        }

        return outcome;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var _ in signals.Reader.ReadAllAsync(stoppingToken))
            {
                await ApplySafelyAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            signals.Writer.TryComplete();
        }
    }

    private async Task ApplySafelyAsync(CancellationToken stoppingToken)
    {
        try
        {
            await ApplyPendingAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailed(ex);
        }
    }

    private void OnScanCompleted(object? sender, ScanResult result) => signals.Writer.TryWrite(result.LibraryId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Imported {Metadata} metadata edits, {Progress} reading positions, {Favourites} favourites and {Annotations} annotations after a scan; {Remaining} still wait for their books")]
    private partial void LogApplied(int metadata, int progress, int favourites, int annotations, int remaining);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pending imported data could not be applied")]
    private partial void LogFailed(Exception exception);
}
