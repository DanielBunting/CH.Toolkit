using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ClickHouseSharp.Types;
using ClickHouseSharp.Migrations.Diff;
using ClickHouseSharp.Migrations.Runner;

namespace ClickHouseSharp.Migrations.Engine;

/// <summary>
/// Configuration options for <see cref="MigrationEngine"/>.
/// </summary>
public sealed record MigrationEngineOptions
{
    /// <summary>
    /// ClickHouse connection string.
    /// </summary>
    public required string ConnectionString { get; init; }

    /// <summary>
    /// Factory for creating database connections.
    /// </summary>
    public required IDbConnectionFactory ConnectionFactory { get; init; }

    /// <summary>
    /// Target database name. Defaults to "default".
    /// </summary>
    public string Database { get; init; } = "default";

    /// <summary>
    /// Optional cluster name for ON CLUSTER DDL statements.
    /// </summary>
    public string? ClusterName { get; init; }

    /// <summary>
    /// Policy controlling whether destructive operations (DROP TABLE, DROP COLUMN) are allowed.
    /// </summary>
    public SafetyPolicy SafetyPolicy { get; init; } = SafetyPolicy.Default;

    /// <summary>
    /// Configuration for the distributed migration lock.
    /// </summary>
    public MigrationLockOptions LockOptions { get; init; } = new();

    /// <summary>
    /// Optional type mapping overrides for CLR-to-ClickHouse type resolution.
    /// </summary>
    public TypeMappingOptions? TypeMappings { get; init; }

    /// <summary>
    /// Migration lifecycle hooks.
    /// </summary>
    public IReadOnlyList<IMigrationHook> Hooks { get; init; } = [];

    /// <summary>
    /// Handlers for custom schema operations.
    /// </summary>
    public IReadOnlyList<ICustomOperationHandler> CustomOperationHandlers { get; init; } = [];

    /// <summary>
    /// Logger factory for migration engine logging.
    /// </summary>
    public ILoggerFactory LoggerFactory { get; init; } = NullLoggerFactory.Instance;
}
