using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ClickHouseSharp.Types;
using ClickHouseSharp.Migrations.Diff;
using ClickHouseSharp.Migrations.Runner;

namespace ClickHouseSharp.Migrations.Engine;

public sealed record MigrationEngineOptions
{
    public required string ConnectionString { get; init; }
    public required IDbConnectionFactory ConnectionFactory { get; init; }
    public string Database { get; init; } = "default";
    public string? ClusterName { get; init; }
    public SafetyPolicy SafetyPolicy { get; init; } = SafetyPolicy.Default;
    public MigrationLockOptions LockOptions { get; init; } = new();
    public TypeMappingOptions? TypeMappings { get; init; }
    public IReadOnlyList<IMigrationHook> Hooks { get; init; } = [];
    public IReadOnlyList<ICustomOperationHandler> CustomOperationHandlers { get; init; } = [];
    public ILoggerFactory LoggerFactory { get; init; } = NullLoggerFactory.Instance;
}
