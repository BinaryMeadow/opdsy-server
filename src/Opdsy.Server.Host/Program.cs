using Microsoft.Extensions.Options;
using Opdsy.Server.Host;

if (args is [HealthProbe.Argument])
{
    return await HealthProbe.RunAsync(Environment.GetEnvironmentVariable("Opdsy__Port"));
}

if (args is [Opdsy.Server.Host.Operations.RestoreCommand.Argument, ..])
{
    return await Opdsy.Server.Host.Operations.RestoreCommand.RunAsync(args, Console.Out, Console.Error, Environment.GetEnvironmentVariable, TimeProvider.System, CancellationToken.None);
}

var builder = WebApplication.CreateBuilder(args);
builder.AddOpdsyServer();
var app = builder.Build();
app.UseOpdsyPipeline();

try
{
    await app.RunAsync();
    return 0;
}
catch (OptionsValidationException ex)
{
    StartupLog.InvalidConfiguration(app.Logger, ex.Message);
    return 1;
}
