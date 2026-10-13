using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Opdsy.Server.Library.Pages;

namespace Opdsy.Server.Library.Covers;

internal sealed partial class CacheIndexWarmer(ImageCache covers, PageCache pages, ILogger<CacheIndexWarmer> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.Run(Warm, stoppingToken);

    private void Warm()
    {
        try
        {
            covers.Warm();
            pages.Cache.Warm();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogWarmFailed(ex.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not index the image cache at start-up: {Reason}")]
    private partial void LogWarmFailed(string reason);
}
