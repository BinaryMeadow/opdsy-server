using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Opdsy.Server.Data;
using Opdsy.Server.Library.Audiobooks;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Covers;
using Opdsy.Server.Library.Diagnostics;
using Opdsy.Server.Library.Organisation;
using Opdsy.Server.Library.Organisation.Import;
using Opdsy.Server.Library.Pages;
using Opdsy.Server.Library.Publications;
using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Metadata;
using Opdsy.Server.Metadata.Audio;
using Opdsy.Server.Metadata.Comics;
using Opdsy.Server.Metadata.Epub;
using Opdsy.Server.Metadata.FictionBook;
using Opdsy.Server.Metadata.Mobi;
using Opdsy.Server.Metadata.Pages;
using Opdsy.Server.Metadata.Pdf;
using Opdsy.Server.Metadata.Text;

namespace Opdsy.Server.Library;

public static class LibraryServiceCollectionExtensions
{
    public const string CacheDirectoryName = "cache";
    public const string OrganisationDirectoryName = "organisation";

    public static IServiceCollection AddOpdsyLibrary(this IServiceCollection services, string sectionName = LibraryOptions.SectionName)
    {
        services.AddOptions<LibraryOptions>().BindConfiguration(sectionName).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<LibraryOptions>, LibraryOptionsValidator>());
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(sp => sp.GetRequiredService<IOptions<LibraryOptions>>().Value.Formats.ToLimits());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBookReader, EpubBookReader>(sp => new EpubBookReader(sp.GetRequiredService<FormatLimits>())));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBookReader, PdfBookReader>(sp => new PdfBookReader(sp.GetRequiredService<FormatLimits>())));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBookReader, MobiBookReader>(sp => new MobiBookReader(sp.GetRequiredService<FormatLimits>())));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBookReader, Fb2BookReader>(sp => new Fb2BookReader(sp.GetRequiredService<FormatLimits>())));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBookReader, MarkdownBookReader>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBookReader, PlainTextBookReader>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBookReader, ComicArchiveReader>(sp => new ComicArchiveReader(sp.GetRequiredService<FormatLimits>())));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBookReader, AudioBookReader>(sp => new AudioBookReader(sp.GetRequiredService<FormatLimits>())));
        services.TryAddSingleton(sp => new BookReaderRegistry(sp.GetServices<IBookReader>()));
        services.TryAddSingleton(sp =>
        {
            var value = sp.GetRequiredService<IOptions<LibraryOptions>>().Value;
            return new ImageCache(
                Path.Join(value.ConfigDirectory, CacheDirectoryName),
                value.Cache.SizeLimitMegabytes * 1024L * 1024L,
                sp.GetRequiredService<TimeProvider>(),
                [PageCache.DirectoryName]);
        });
        services.TryAddSingleton(sp =>
        {
            var value = sp.GetRequiredService<IOptions<LibraryOptions>>().Value;
            return new PageCache(new ImageCache(
                Path.Join(value.ConfigDirectory, CacheDirectoryName, PageCache.DirectoryName),
                value.Pages.CacheSizeLimitMegabytes * 1024L * 1024L,
                sp.GetRequiredService<TimeProvider>()));
        });
        services.TryAddSingleton(sp => new ComicPageReader(sp.GetRequiredService<FormatLimits>()));
        services.TryAddSingleton(sp => new PdfPageRenderer(sp.GetRequiredService<FormatLimits>()));
        services.TryAddSingleton<PageService>();
        services.TryAddSingleton(sp => new CustomCoverStore(Path.Join(sp.GetRequiredService<IOptions<LibraryOptions>>().Value.ConfigDirectory, CustomCoverStore.DirectoryName)));
        services.TryAddSingleton<CoverStore>();
        services.TryAddSingleton<BookExtractor>();
        services.TryAddSingleton<PublicationWriter>();
        services.TryAddSingleton<AudiobookGrouper>();
        services.TryAddSingleton<ScanBatchProcessor>();
        services.TryAddSingleton<PublicationReconciler>();
        services.TryAddSingleton<ScanFinaliser>();
        services.TryAddSingleton<LibraryDefinitionStore>();
        AddCatalogue(services);
        services.TryAddSingleton<FolderIndexer>();
        services.TryAddSingleton(sp => new ImportStore(Path.Join(sp.GetRequiredService<IOptions<LibraryOptions>>().Value.ConfigDirectory, OrganisationDirectoryName, "batches")));
        services.TryAddSingleton<IFileMover, FileMover>();
        services.TryAddSingleton<ImportPlanner>();
        services.TryAddSingleton<ImportExecutor>();
        services.TryAddSingleton<ImportService>();
        services.TryAddSingleton<ImportRecoveryService>();
        services.TryAddSingleton<IncomingFolderService>();
        services.TryAddSingleton<OrganisationPreviewService>();
        services.TryAddSingleton<ScanProgressTracker>();
        services.TryAddSingleton<LibraryScanner>();
        services.TryAddSingleton<ScanSchedule>();
        services.TryAddSingleton<ScanCoordinator>();
        services.TryAddSingleton<ILibraryScanScheduler>(sp => sp.GetRequiredService<ScanCoordinator>());
        services.AddHostedService(sp => sp.GetRequiredService<ImportRecoveryService>());
        services.AddHostedService(sp => sp.GetRequiredService<ScanCoordinator>());
        services.AddHostedService(sp => sp.GetRequiredService<IncomingFolderService>());
        services.AddHostedService<CacheIndexWarmer>();
        services.AddHostedService<ThumbnailRecompressor>();
        AddDiagnostics(services);
        services.TryAddScoped<MetadataOverrideService>();
        services.TryAddScoped<AudiobookService>();
        return services;
    }

    private static void AddCatalogue(IServiceCollection services)
    {
        services.TryAddSingleton<LibraryCatalogue>();
        services.TryAddSingleton<IConfiguredLibraries>(sp => sp.GetRequiredService<LibraryCatalogue>());
    }

    private static void AddDiagnostics(IServiceCollection services)
    {
        services.AddMetrics();
        services.TryAddSingleton<LibraryMetrics>();
        services.TryAddSingleton<LibraryMetricsCollector>();
        services.AddHostedService(sp => sp.GetRequiredService<LibraryMetricsCollector>());
    }
}
