using System.Reflection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ClickHouseSharp.Migrations;
using ClickHouseSharp.Migrations.Engine;

namespace ClickHouseSharp.DependencyInjection;

internal sealed class MigrationHostedServiceOptions
{
    public Assembly? MigrationsAssembly { get; init; }
}

internal sealed class MigrationHostedService : IHostedService
{
    private readonly MigrationEngine _engine;
    private readonly MigrationHostedServiceOptions _options;
    private readonly ILogger<MigrationHostedService> _logger;

    public MigrationHostedService(
        MigrationEngine engine,
        MigrationHostedServiceOptions options,
        ILoggerFactory? loggerFactory = null)
    {
        _engine = engine;
        _options = options;
        _logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<MigrationHostedService>();
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var assembly = _options.MigrationsAssembly ?? Assembly.GetEntryAssembly()
            ?? throw new InvalidOperationException("Could not determine entry assembly. Pass the assembly explicitly.");

        var migrations = MigrationDiscovery.FromAssembly(assembly);
        if (migrations.Count == 0)
            return;

        _logger.LogInformation("Starting ClickHouseSharp migration on startup ({Count} migration(s) discovered)", migrations.Count);

        var result = await _engine.MigrateAsync(migrations, cancellationToken);
        if (!result.Success)
        {
            var detail = result.FailedStep is { } fs
                ? $"Step '{fs.MigrationId}' ({fs.MigrationName}) failed: {fs.Error}"
                : result.Error ?? "Unknown error";
            _logger.LogError("ClickHouseSharp migration failed: {Detail}", detail);
            throw new InvalidOperationException($"ClickHouseSharp migration failed. {detail}");
        }

        _logger.LogInformation("ClickHouseSharp migration completed (Applied: {Applied}, Skipped: {Skipped})",
            result.Applied.Count, result.Skipped.Count);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
