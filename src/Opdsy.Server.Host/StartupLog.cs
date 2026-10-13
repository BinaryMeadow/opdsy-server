namespace Opdsy.Server.Host;

internal static partial class StartupLog
{
    [LoggerMessage(Level = LogLevel.Critical, Message = "Invalid configuration: {Failures}")]
    public static partial void InvalidConfiguration(ILogger logger, string failures);
}
