using Microsoft.Extensions.Logging;
using ClickHouseSharp.Introspection;
using ClickHouseSharp.Schema;
using ClickHouseSharp.Migrations.CodeGen;
using ClickHouseSharp.Migrations.Diff;
using ClickHouseSharp.Migrations.Runner;

namespace ClickHouseSharp.Migrations.Engine;

public class MigrationEngine
{
    private readonly MigrationEngineOptions _options;
    private readonly ILogger<MigrationEngine> _logger;

    public MigrationEngine(MigrationEngineOptions options)
    {
        _options = options;
        _logger = options.LoggerFactory.CreateLogger<MigrationEngine>();
    }

    /// <summary>
    /// Returns a connection string with the Database set to <see cref="MigrationEngineOptions.Database"/>,
    /// so that unqualified table references (e.g. in materialized view SELECT queries) resolve correctly.
    /// </summary>
    private string GetConnectionStringWithDatabase()
    {
        var builder = new System.Data.Common.DbConnectionStringBuilder
        {
            ConnectionString = _options.ConnectionString
        };
        builder["Database"] = _options.Database;
        return builder.ConnectionString;
    }

    public async Task<IReadOnlyList<SchemaOperation>> DiffAsync(
        DatabaseSchema desiredSchema,
        CancellationToken ct = default)
    {
        _logger.LogInformation("Introspecting schema for database {Database}", _options.Database);

        await using var connection = _options.ConnectionFactory.CreateConnection(_options.ConnectionString);
        await connection.OpenAsync(ct);

        var introspector = new SchemaIntrospector(connection);
        DatabaseSchema currentSchema;
        try
        {
            currentSchema = await introspector.IntrospectAsync(_options.Database, ct);
        }
        catch
        {
            // Database may not exist yet
            currentSchema = new DatabaseSchema(_options.Database, []);
        }

        var differ = new SchemaDiffer();
        return differ.Diff(desiredSchema, currentSchema);
    }

    public GeneratedMigrationSet GenerateMigration(
        string name,
        IReadOnlyList<SchemaOperation> operations)
    {
        var migrationId = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        var generator = new MigrationCodeGenerator();
        var ddlOptions = new DdlOptions { ClusterName = _options.ClusterName };

        return generator.GenerateMigrationSet(name, migrationId, operations, ddlOptions);
    }

    public async Task<MigrationResult> MigrateAsync(
        IReadOnlyList<MigrationBase> migrations,
        CancellationToken ct = default)
    {
        _logger.LogInformation("Starting migration run");

        await using var connection = _options.ConnectionFactory.CreateConnection(GetConnectionStringWithDatabase());
        await connection.OpenAsync(ct);

        var historyStore = new MigrationHistoryStore(connection, _options.Database, _options.LoggerFactory);
        var migrationLock = new MigrationLock(connection, _options.Database, _options.LockOptions, _options.LoggerFactory);
        var runner = new MigrationRunner(
            connection,
            historyStore,
            migrationLock,
            new MigrationRunnerOptions
            {
                Database = _options.Database,
                DdlOptions = new DdlOptions { ClusterName = _options.ClusterName },
                SafetyPolicy = _options.SafetyPolicy,
                Hooks = _options.Hooks,
                CustomOperationHandlers = _options.CustomOperationHandlers
            },
            _options.LoggerFactory);

        var result = await runner.MigrateAsync(migrations, ct);

        _logger.LogInformation("Migration run completed (Applied: {Applied}, Skipped: {Skipped})",
            result.Applied.Count, result.Skipped.Count);

        return result;
    }

    public async Task<IReadOnlyList<MigrationInfo>> GetPendingAsync(
        IReadOnlyList<MigrationBase> migrations,
        CancellationToken ct = default)
    {
        await using var connection = _options.ConnectionFactory.CreateConnection(GetConnectionStringWithDatabase());
        await connection.OpenAsync(ct);

        var historyStore = new MigrationHistoryStore(connection, _options.Database, _options.LoggerFactory);
        var migrationLock = new MigrationLock(connection, _options.Database, _options.LockOptions, _options.LoggerFactory);
        var runner = new MigrationRunner(
            connection,
            historyStore,
            migrationLock,
            new MigrationRunnerOptions { Database = _options.Database },
            _options.LoggerFactory);

        return await runner.GetPendingAsync(migrations, ct);
    }
}
