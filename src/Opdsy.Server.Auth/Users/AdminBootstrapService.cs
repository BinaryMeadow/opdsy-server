using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Opdsy.Server.Auth.Users;

internal sealed partial class AdminBootstrapService(
    ISetupService setup,
    IOptions<SetupOptions> options,
    ILogger<AdminBootstrapService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var configured = options.Value;
        if (!configured.IsConfigured)
        {
            if (await setup.IsSetupRequiredAsync(cancellationToken))
            {
                SetupPending(logger);
            }

            return;
        }

        if (!await setup.IsSetupRequiredAsync(cancellationToken))
        {
            BootstrapIgnored(logger);
            return;
        }

        var result = await setup.CreateFirstAdministratorAsync(
            configured.AdminUser,
            configured.AdminPassword,
            null,
            AuditActor.System,
            AuditEventTypes.BootstrapAdminCreated,
            cancellationToken);
        if (result.Succeeded)
        {
            BootstrapCreated(logger, result.Value!.UserName);
        }
        else
        {
            BootstrapRejected(logger, result.Error!.Message);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(EventId = 3001, Level = LogLevel.Warning, Message = "No administrator exists. Complete setup with POST /api/setup or set Opdsy:Setup:AdminUser and Opdsy:Setup:AdminPassword.")]
    private static partial void SetupPending(ILogger logger);

    [LoggerMessage(EventId = 3002, Level = LogLevel.Information, Message = "Created the first administrator {UserName} from configuration")]
    private static partial void BootstrapCreated(ILogger logger, string userName);

    [LoggerMessage(EventId = 3003, Level = LogLevel.Information, Message = "Ignored the configured setup administrator because an administrator already exists")]
    private static partial void BootstrapIgnored(ILogger logger);

    [LoggerMessage(EventId = 3004, Level = LogLevel.Error, Message = "Could not create the configured setup administrator: {Reason}")]
    private static partial void BootstrapRejected(ILogger logger, string reason);
}
