using Microsoft.Extensions.Options;
using Opdsy.Server.Data;

namespace Opdsy.Server.Host;

internal sealed class DatabaseStartupService(IServiceScopeFactory scopeFactory, IOptions<ServerOptions> options) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(options.Value.ConfigDirectory);
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitialiser>().InitialiseAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
