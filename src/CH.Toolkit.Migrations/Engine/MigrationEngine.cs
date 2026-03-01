using Microsoft.Extensions.Logging;
using CH.Toolkit.Introspection;
using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using CH.Toolkit.Migrations.CodeGen;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Migrations.Runner;

namespace CH.Toolkit.Migrations.Engine;

/// <summary>
/// Orchestrates schema diffing, migration code generation, and migration execution against a ClickHouse database.
/// </summary>
public class MigrationEngine
{
    private readonly MigrationEngineOptions _options;
    private readonly ILogger<MigrationEngine> _logger;

    /// <summary>
    /// Creates a new migration engine with the specified options.
    /// </summary>
    /// <param name="options">Configuration options for the engine.</param>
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

    /// <summary>
    /// Compares the desired schema against the current database schema and returns the operations needed to reconcile them.
    /// </summary>
    /// <param name="desiredSchema">The target database schema.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The list of schema operations needed to reach the desired state.</returns>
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

    /// <summary>
    /// Generates C# migration source files from the provided schema operations.
    /// </summary>
    /// <param name="name">The migration name.</param>
    /// <param name="operations">The schema operations to include in the migration.</param>
    /// <returns>The generated migration source files.</returns>
    public GeneratedMigrationSet GenerateMigration(
        string name,
        IReadOnlyList<SchemaOperation> operations)
    {
        var migrationId = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        var generator = new MigrationCodeGenerator();
        var ddlOptions = new DdlOptions { ClusterName = _options.ClusterName };

        return generator.GenerateMigrationSet(name, migrationId, operations, ddlOptions);
    }

    /// <summary>
    /// Applies the given migrations to the database, skipping any that have already been applied.
    /// </summary>
    /// <param name="migrations">The migrations to apply.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result containing applied and skipped migration details.</returns>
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

    /// <summary>
    /// Previews what SQL would be executed for the given migrations without actually running them.
    /// Checks history, validates checksums, evaluates safety policy, and compiles operations to SQL.
    /// </summary>
    /// <param name="migrations">The migrations to preview.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A dry-run result containing SQL statements and any blocked operations.</returns>
    public async Task<DryRunResult> DryRunAsync(
        IReadOnlyList<MigrationBase> migrations,
        CancellationToken ct = default)
    {
        _logger.LogInformation("Starting dry-run preview");

        await using var connection = _options.ConnectionFactory.CreateConnection(GetConnectionStringWithDatabase());
        await connection.OpenAsync(ct);

        var historyStore = new MigrationHistoryStore(connection, _options.Database, _options.LoggerFactory);
        await historyStore.InitializeAsync(ct);

        var applied = await historyStore.GetAppliedAsync(ct);
        var appliedDict = applied.ToDictionary(a => a.Id);

        // Validate checksums
        var mismatches = new List<ChecksumMismatch>();
        foreach (var migration in migrations)
        {
            if (appliedDict.TryGetValue(migration.Id, out var existing))
            {
                var currentChecksum = MigrationRunner.ComputeChecksum(migration);
                if (currentChecksum != existing.Checksum)
                    mismatches.Add(new ChecksumMismatch(migration.Id, existing.Checksum, currentChecksum));
            }
        }

        // Build dry-run steps for pending migrations
        var compiler = new DdlCompiler(new DdlOptions { ClusterName = _options.ClusterName });
        var renderer = new ClickHouseSqlRenderer();
        var steps = new List<DryRunStep>();

        foreach (var migration in migrations.OrderBy(m => m.Id))
        {
            if (appliedDict.ContainsKey(migration.Id))
                continue;

            var builder = new MigrationBuilder();
            migration.Up(builder);

            var blocked = _options.SafetyPolicy.Validate(builder.Operations);
            var blockedReasons = blocked.Select(b => b.Reason).ToList();

            var sqlStatements = new List<string>();
            foreach (var op in builder.Operations)
            {
                var nodes = MigrationCodeGenerator.CompileOperation(op, compiler, _options.Database);
                foreach (var node in nodes)
                    sqlStatements.Add(renderer.Render(node));
            }

            steps.Add(new DryRunStep(migration.Id, migration.Name, sqlStatements, blockedReasons));
        }

        _logger.LogInformation("Dry-run complete: {StepCount} pending migration(s)", steps.Count);
        return new DryRunResult(steps, mismatches);
    }

    /// <summary>
    /// Returns the list of previously applied migrations from the database history.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The applied migrations with their IDs, names, and timestamps.</returns>
    public async Task<IReadOnlyList<AppliedMigration>> GetAppliedAsync(
        CancellationToken ct = default)
    {
        await using var connection = _options.ConnectionFactory.CreateConnection(GetConnectionStringWithDatabase());
        await connection.OpenAsync(ct);

        var historyStore = new MigrationHistoryStore(connection, _options.Database, _options.LoggerFactory);
        await historyStore.InitializeAsync(ct);

        return await historyStore.GetAppliedAsync(ct);
    }

    /// <summary>
    /// Returns the list of migrations that have not yet been applied.
    /// </summary>
    /// <param name="migrations">All known migrations.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The pending migrations.</returns>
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
