using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ClickHouseSharp.Data;
using ClickHouseSharp.Migrations.Engine;

namespace ClickHouseSharp.DependencyInjection;

/// <summary>Extension methods for registering ClickHouseSharp services with Microsoft.Extensions.DependencyInjection.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers <see cref="MigrationEngine"/> with the provided options.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">Migration engine configuration.</param>
    /// <returns>The service collection for chaining.</returns>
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

    /// <summary>Registers <see cref="MigrationEngine"/> using individual parameters.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">ClickHouse connection string.</param>
    /// <param name="database">Target database name.</param>
    /// <param name="clusterName">Optional cluster name for replicated DDL.</param>
    /// <param name="connectionFactory">Optional custom connection factory.</param>
    /// <returns>The service collection for chaining.</returns>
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

    /// <summary>Registers a hosted service that automatically applies pending migrations on application startup.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="migrationsAssembly">Assembly containing migration classes. Defaults to the calling assembly.</param>
    /// <returns>The service collection for chaining.</returns>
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

    /// <summary>Registers <see cref="ClickHouseContext"/> as a scoped service.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">ClickHouse connection string.</param>
    /// <param name="database">Target database name.</param>
    /// <returns>The service collection for chaining.</returns>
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

    /// <summary>Registers a custom <see cref="ClickHouseContext"/> subclass as a scoped service.</summary>
    /// <typeparam name="TContext">The custom context type.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="options">Context configuration options.</param>
    /// <returns>The service collection for chaining.</returns>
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
