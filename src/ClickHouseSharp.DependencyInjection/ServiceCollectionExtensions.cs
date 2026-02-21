using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ClickHouseSharp.Data;
using ClickHouseSharp.Migrations.Engine;

namespace ClickHouseSharp.DependencyInjection;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddClickHouseSharp(
        this IServiceCollection services,
        MigrationEngineOptions options)
    {
        services.TryAddSingleton(options);
        services.TryAddSingleton(sp =>
        {
            var opts = sp.GetRequiredService<MigrationEngineOptions>();
            var loggerFactory = sp.GetService<ILoggerFactory>();
            var effectiveOptions = loggerFactory is not null
                ? opts with { LoggerFactory = loggerFactory }
                : opts;
            return new MigrationEngine(effectiveOptions);
        });
        return services;
    }

    public static IServiceCollection AddClickHouseSharp(
        this IServiceCollection services,
        string connectionString,
        string database = "default",
        string? clusterName = null,
        IDbConnectionFactory? connectionFactory = null)
    {
        return services.AddClickHouseSharp(new MigrationEngineOptions
        {
            ConnectionString = connectionString,
            ConnectionFactory = connectionFactory ?? new ClickHouseConnectionFactory(),
            Database = database,
            ClusterName = clusterName
        });
    }

    public static IServiceCollection AddClickHouseSharpMigrateOnStartup(
        this IServiceCollection services,
        Assembly? migrationsAssembly = null)
    {
        services.AddSingleton(new MigrationHostedServiceOptions
        {
            MigrationsAssembly = migrationsAssembly
        });
        services.AddHostedService<MigrationHostedService>();
        return services;
    }

    public static IServiceCollection AddClickHouseContext(
        this IServiceCollection services,
        string connectionString,
        string database = "default")
    {
        var options = new ClickHouseContextOptions
        {
            ConnectionString = connectionString,
            Database = database
        };
        services.TryAddSingleton(options);
        services.TryAddScoped<ClickHouseContext>();
        return services;
    }

    public static IServiceCollection AddClickHouseContext<TContext>(
        this IServiceCollection services,
        ClickHouseContextOptions options)
        where TContext : ClickHouseContext
    {
        services.TryAddSingleton(options);
        services.TryAddScoped(sp =>
            ActivatorUtilities.CreateInstance<TContext>(sp, sp.GetRequiredService<ClickHouseContextOptions>()));
        services.TryAddScoped<ClickHouseContext>(sp => sp.GetRequiredService<TContext>());
        return services;
    }
}
