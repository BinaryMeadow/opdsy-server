using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Opdsy.Server.Admin.Backups;
using Opdsy.Server.Admin.Collections;
using Opdsy.Server.Admin.Diagnostics;
using Opdsy.Server.Admin.Dictionaries;
using Opdsy.Server.Admin.Duplicates;
using Opdsy.Server.Admin.Libraries;
using Opdsy.Server.Admin.Logs;
using Opdsy.Server.Admin.OnlineMetadata;
using Opdsy.Server.Admin.Publications;
using Opdsy.Server.Admin.Settings;
using Opdsy.Server.Admin.Transfer;
using Opdsy.Server.Admin.Updates;
using Opdsy.Server.Admin.Uploads;
using Opdsy.Server.Admin.Voices;
using Opdsy.Server.Admin.Voices.Speech;
using Opdsy.Server.Metadata.Online;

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
        services.AddHostedService(provider => provider.GetRequiredService<ServerClock>());
        services.TryAddSingleton<AdminSettingsStore>();
        services.TryAddSingleton<LogRetentionService>();
        services.AddHostedService(sp => sp.GetRequiredService<LogRetentionService>());
        services.TryAddSingleton<UpdateChecker>();
        services.TryAddSingleton<ReleaseNotes>();
        services.TryAddSingleton<DictionaryCatalogue>();
        services.TryAddSingleton<DictionaryService>();
        services.AddHttpClient(DictionaryService.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromMinutes(2);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("OPDSy-Server");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.TryAddSingleton<VoiceCatalogue>();
        services.TryAddSingleton<VoiceService>();
        services.TryAddSingleton<SpeechService>();
        services.AddHttpClient(VoiceService.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromMinutes(30);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("OPDSy-Server");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddHttpClient(UpdateChecker.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("OPDSy-Server");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        });
        services.TryAddScoped<LibraryAdminService>();
        services.TryAddScoped<ScanAdminService>();
        services.TryAddScoped<PublicationAdminService>();
        services.TryAddScoped<PublicationDeletionService>();
        services.TryAddScoped<SystemAdminService>();
        services.TryAddScoped<CollectionAdminService>();
        services.AddOptions<UploadOptions>().BindConfiguration(UploadOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.TryAddScoped<UploadService>();
        services.TryAddScoped<DuplicateService>();
        services.TryAddScoped<AuthorDuplicateService>();
        AddOnlineMetadata(services);
        return services;
    }

    private static void AddOnlineMetadata(IServiceCollection services)
    {
        services.AddOptions<OnlineMetadataOptions>().BindConfiguration(OnlineMetadataOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.TryAddSingleton(_ => MetadataProviderRegistry.CreateDefault());
        services.TryAddSingleton<OnlineMetadataSettingsService>();
        services.TryAddSingleton<MetadataCacheStore>();
        services.TryAddSingleton<OnlineMetadataClient>();
        services.TryAddSingleton<MetadataCandidateCache>();
        services.AddHttpClient(OnlineMetadataClient.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromMinutes(5);
                client.DefaultRequestHeaders.UserAgent.ParseAdd(OnlineMetadataClient.UserAgent);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = System.Net.DecompressionMethods.All, UseCookies = false });
        services.TryAddScoped<SuggestionLedger>();
        services.TryAddScoped<MetadataLookupService>();
        services.TryAddScoped<MetadataLockService>();
        services.TryAddScoped<ContributorMetadataService>();
        services.TryAddScoped<Opdsy.Server.Data.IContributorPhotos>(provider => provider.GetRequiredService<ContributorMetadataService>());
        services.TryAddSingleton<MetadataJobRunner>();
        services.AddHostedService(sp => sp.GetRequiredService<MetadataJobRunner>());
        services.TryAddScoped<MetadataSuggestionService>();
        services.TryAddSingleton<MetadataSuggestionScanner>();
        services.AddHostedService(sp => sp.GetRequiredService<MetadataSuggestionScanner>());
    }

    private static void AddOperations(IServiceCollection services)
    {
        services.AddOptions<BackupOptions>().BindConfiguration(BackupOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.TryAddSingleton<BackupService>();
        services.AddHostedService<BackupScheduler>();
        services.AddOptions<Maintenance.HousekeepingOptions>().BindConfiguration(Maintenance.HousekeepingOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.TryAddSingleton<Maintenance.AuditRetentionService>();
        services.TryAddSingleton<Maintenance.HousekeepingService>();
        services.AddHostedService(sp => sp.GetRequiredService<Maintenance.HousekeepingService>());
        services.TryAddSingleton<PendingTransferStore>();
        services.TryAddSingleton<PendingTransferService>();
        services.AddHostedService(sp => sp.GetRequiredService<PendingTransferService>());
        services.TryAddScoped<TransferApplier>();
        services.TryAddScoped<TransferExporter>();
        services.TryAddScoped<TransferImporter>();
    }
}
