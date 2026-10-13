using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Opdsy.Server.Admin.Backups;
using Opdsy.Server.Admin.Diagnostics;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Admin.Logs;
using Opdsy.Server.Admin.Publications;
using Opdsy.Server.Admin.Settings;
using Opdsy.Server.Admin.Transfer;
using Opdsy.Server.Admin.Updates;

namespace Opdsy.Server.Admin;

public static class AdminServiceCollectionExtensions
{
    public static IServiceCollection AddOpdsyAdmin(this IServiceCollection services)
    {
        services.AddOptions<UpdateOptions>().BindConfiguration(UpdateOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        AddOperations(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<LogBuffer>();
        services.TryAddSingleton<ServerClock>();
        services.TryAddSingleton<AdminSettingsStore>();
        services.TryAddSingleton<UpdateChecker>();
        services.AddHttpClient(UpdateChecker.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("OPDSy-Server");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        });
        services.TryAddScoped<LibraryAdminService>();
        services.TryAddScoped<ScanAdminService>();
        services.TryAddScoped<PublicationAdminService>();
        services.TryAddScoped<SystemAdminService>();
        return services;
    }

    private static void AddOperations(IServiceCollection services)
    {
        services.AddOptions<BackupOptions>().BindConfiguration(BackupOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.TryAddSingleton<BackupService>();
        services.AddHostedService<BackupScheduler>();
        services.TryAddSingleton<PendingTransferStore>();
        services.TryAddSingleton<PendingTransferService>();
        services.AddHostedService(sp => sp.GetRequiredService<PendingTransferService>());
        services.TryAddScoped<TransferApplier>();
        services.TryAddScoped<TransferExporter>();
        services.TryAddScoped<TransferImporter>();
    }
}
