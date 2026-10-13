using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Opdsy.Server.Library.Organisation.Import;

public sealed partial class ImportRecoveryService(ImportStore store, ImportExecutor executor, ILogger<ImportRecoveryService> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        RecoverAll();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public int RecoverAll()
    {
        var recovered = 0;
        foreach (var batchId in store.BatchIds())
        {
            try
            {
                if (store.LoadPlan(batchId) is { } plan && executor.Recover(plan))
                {
                    recovered++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                LogRecoveryFailed(batchId, ex.Message);
            }
        }

        return recovered;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Import batch {BatchId} could not be recovered: {Reason}")]
    private partial void LogRecoveryFailed(string batchId, string reason);
}
