using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Opdsy.Server.Library.Covers;

internal sealed partial class ThumbnailRecompressor(CoverStore covers, ILogger<ThumbnailRecompressor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            var count = await covers.RecompressThumbnailsAsync(stoppingToken);
            if (count > 0)
            {
                LogRecompressed(count);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DbUpdateException or SqliteException)
        {
            LogFailed(ex.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Re-encoded the thumbnails of {Count} covers as JPEG")]
    private partial void LogRecompressed(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not re-encode PNG thumbnails: {Reason}")]
    private partial void LogFailed(string reason);
}
