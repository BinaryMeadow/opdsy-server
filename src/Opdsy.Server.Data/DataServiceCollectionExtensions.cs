using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Opdsy.Server.Data;

public static class DataServiceCollectionExtensions
{
    public const string DatabaseFileName = "opdsy.db";

    public static IServiceCollection AddOpdsyData(this IServiceCollection services, Func<IServiceProvider, string> configDirectory)
    {
        ArgumentNullException.ThrowIfNull(configDirectory);
        services.TryAddSingleton<CatalogueVersion>();
        services.TryAddSingleton<CatalogueCommandInterceptor>();
        services.TryAddSingleton<CatalogueTransactionInterceptor>();
        services.TryAddSingleton<NaturalCollationInterceptor>();
        services.AddDbContext<OpdsyDbContext>((sp, o) => o.UseSqlite(BuildConnectionString(configDirectory(sp)))
            .AddInterceptors(
                sp.GetRequiredService<CatalogueCommandInterceptor>(),
                sp.GetRequiredService<CatalogueTransactionInterceptor>(),
                sp.GetRequiredService<NaturalCollationInterceptor>()));
        services.AddScoped<DatabaseInitialiser>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }

    public static string DatabasePath(string configDirectory) => Path.Combine(configDirectory, DatabaseFileName);

    public static string BuildConnectionString(string configDirectory) =>
        new SqliteConnectionStringBuilder { DataSource = DatabasePath(configDirectory) }.ToString();
}
