using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Migrations.Diff;

namespace ClickHouseSharp.Migrations.Runner;

public class MigrationRunner
{
    private readonly DbConnection _connection;
    private readonly MigrationHistoryStore _historyStore;
    private readonly MigrationLock _migrationLock;
    private readonly MigrationRunnerOptions _options;
    private readonly ILogger<MigrationRunner> _logger;

    internal MigrationRunner(
        DbConnection connection,
        MigrationHistoryStore historyStore,
        MigrationLock migrationLock,
        MigrationRunnerOptions options,
        ILoggerFactory? loggerFactory = null)
    {
        _connection = connection;
        _historyStore = historyStore;
        _migrationLock = migrationLock;
        _options = options;
        _logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<MigrationRunner>();
    }

    public async Task<MigrationResult> MigrateAsync(
        IReadOnlyList<MigrationBase> migrations,
        CancellationToken ct = default)
    {
        await _historyStore.InitializeAsync(ct);
        await _migrationLock.AcquireAsync(ct);

        try
        {
            var applied = await _historyStore.GetAppliedAsync(ct);
            var appliedIds = applied.ToDictionary(a => a.Id);

            // Validate checksums
            var mismatches = ValidateChecksums(migrations, appliedIds);
            if (mismatches.Count > 0)
            {
                var msg = string.Join("; ", mismatches.Select(m =>
                    $"Migration '{m.Id}' checksum mismatch: expected {m.Expected}, got {m.Actual}"));
                _logger.LogWarning("Checksum mismatch detected: {Message}", msg);
                return new MigrationResult([], [], false, msg);
            }

            // Safety policy validation
            var compiler = new DdlCompiler(_options.DdlOptions);
            var renderer = new ClickHouseSqlRenderer();
            var appliedList = new List<string>();
            var skippedList = new List<string>();
            var steps = new List<StepResult>();

            var pending = migrations.OrderBy(m => m.Id)
                .Where(m => !appliedIds.ContainsKey(m.Id))
                .ToList();

            // BeforeAll hook
            foreach (var hook in _options.Hooks)
                await hook.BeforeAllAsync(pending, ct);

            foreach (var migration in migrations.OrderBy(m => m.Id))
            {
                if (appliedIds.ContainsKey(migration.Id))
                {
                    _logger.LogInformation("Skipping already-applied migration {MigrationId} ({MigrationName})",
                        migration.Id, migration.Name);
                    skippedList.Add(migration.Id);
                    steps.Add(new StepResult(migration.Id, migration.Name, StepStatus.Skipped));
                    continue;
                }

                var builder = new MigrationBuilder();
                migration.Up(builder);

                // Check safety policy
                var blocked = _options.SafetyPolicy.Validate(builder.Operations);
                if (blocked.Count > 0)
                {
                    var reasons = string.Join("; ", blocked.Select(b => b.Reason));
                    _logger.LogError("Migration {MigrationId} blocked by safety policy: {Reasons}",
                        migration.Id, reasons);
                    var failedStep = new StepResult(migration.Id, migration.Name, StepStatus.Failed, reasons);
                    steps.Add(failedStep);
                    var failResult = new MigrationResult(appliedList, skippedList, false, reasons)
                    {
                        Steps = steps,
                        FailedStep = failedStep
                    };
                    foreach (var hook in _options.Hooks)
                        await hook.AfterAllAsync(failResult, ct);
                    return failResult;
                }

                // BeforeMigration hook
                foreach (var hook in _options.Hooks)
                    await hook.BeforeMigrationAsync(migration, ct);

                try
                {
                    // Compile and execute
                    foreach (var op in builder.Operations)
                    {
                        var sqlStatements = CompileOperationWithCustomHandlers(op, compiler, _options.Database);
                        foreach (var sql in sqlStatements)
                        {
                            _logger.LogDebug("Executing SQL: {Sql}", sql);
                            await ExecuteNonQueryAsync(sql, ct);
                        }
                    }

                    // Record
                    var checksum = ComputeChecksum(migration);
                    await _historyStore.RecordAsync(
                        new AppliedMigration(migration.Id, migration.Name, checksum, DateTime.UtcNow), ct);

                    _logger.LogInformation("Applied migration {MigrationId} ({MigrationName})",
                        migration.Id, migration.Name);
                    appliedList.Add(migration.Id);
                    steps.Add(new StepResult(migration.Id, migration.Name, StepStatus.Applied));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Migration {MigrationId} ({MigrationName}) failed",
                        migration.Id, migration.Name);

                    // AfterMigration hook (failure)
                    foreach (var hook in _options.Hooks)
                        await hook.AfterMigrationAsync(migration, false, ct);

                    var failedStep = new StepResult(migration.Id, migration.Name, StepStatus.Failed, ex.Message);
                    steps.Add(failedStep);
                    var failResult = new MigrationResult(appliedList, skippedList, false, ex.Message)
                    {
                        Steps = steps,
                        FailedStep = failedStep
                    };
                    foreach (var hook in _options.Hooks)
                        await hook.AfterAllAsync(failResult, ct);
                    return failResult;
                }

                // AfterMigration hook (success)
                foreach (var hook in _options.Hooks)
                    await hook.AfterMigrationAsync(migration, true, ct);
            }

            var result = new MigrationResult(appliedList, skippedList, true) { Steps = steps };

            // AfterAll hook
            foreach (var hook in _options.Hooks)
                await hook.AfterAllAsync(result, ct);

            return result;
        }
        finally
        {
            await _migrationLock.DisposeAsync();
        }
    }

    public async Task<IReadOnlyList<MigrationInfo>> GetPendingAsync(
        IReadOnlyList<MigrationBase> migrations,
        CancellationToken ct = default)
    {
        await _historyStore.InitializeAsync(ct);
        var applied = await _historyStore.GetAppliedAsync(ct);
        var appliedIds = new HashSet<string>(applied.Select(a => a.Id));

        return migrations
            .Where(m => !appliedIds.Contains(m.Id))
            .OrderBy(m => m.Id)
            .Select(m => new MigrationInfo(m.Id, m.Name, ComputeChecksum(m)))
            .ToList();
    }

    public async Task<IReadOnlyList<ChecksumMismatch>> ValidateAsync(
        IReadOnlyList<MigrationBase> migrations,
        CancellationToken ct = default)
    {
        await _historyStore.InitializeAsync(ct);
        var applied = await _historyStore.GetAppliedAsync(ct);
        var appliedDict = applied.ToDictionary(a => a.Id);
        return ValidateChecksums(migrations, appliedDict);
    }

    private static List<ChecksumMismatch> ValidateChecksums(
        IReadOnlyList<MigrationBase> migrations,
        Dictionary<string, AppliedMigration> applied)
    {
        var mismatches = new List<ChecksumMismatch>();
        foreach (var migration in migrations)
        {
            if (applied.TryGetValue(migration.Id, out var existing))
            {
                var currentChecksum = ComputeChecksum(migration);
                if (currentChecksum != existing.Checksum)
                    mismatches.Add(new ChecksumMismatch(migration.Id, existing.Checksum, currentChecksum));
            }
        }
        return mismatches;
    }

    internal static string ComputeChecksum(MigrationBase migration)
    {
        var builder = new MigrationBuilder();
        migration.Up(builder);

        var sb = new StringBuilder();
        foreach (var op in builder.Operations)
            sb.AppendLine(op.ToString());

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private IReadOnlyList<string> CompileOperationWithCustomHandlers(SchemaOperation op, DdlCompiler compiler, string database)
    {
        // Check custom handlers first
        foreach (var handler in _options.CustomOperationHandlers)
        {
            if (handler.CanHandle(op))
                return handler.CompileSql(op, database);
        }

        // Fall back to built-in compilation
        var nodes = CompileOperation(op, compiler, database);
        var renderer = new ClickHouseSqlRenderer();
        return nodes.Select(n => renderer.Render(n)).ToList();
    }

    private static IReadOnlyList<SqlNode> CompileOperation(SchemaOperation op, DdlCompiler compiler, string database)
    {
        return op switch
        {
            CreateTableOp create => [compiler.CompileCreateTable(create.Table, database)],
            DropTableOp drop => [compiler.CompileDrop(database, drop.TableName)],
            AddColumnOp add => [compiler.CompileAlter(database, add.TableName,
                [new AddColumnAction(new ColumnDefNode(add.Column.Name, add.Column.Type, add.Column.Default, add.Column.Comment, add.Column.Codec, add.Column.TtlExpression))])],
            DropColumnOp drop => [compiler.CompileAlter(database, drop.TableName,
                [new DropColumnAction(drop.ColumnName)])],
            AlterColumnOp alter => [compiler.CompileAlter(database, alter.TableName,
                [new ModifyColumnAction(new ColumnDefNode(alter.NewColumn.Name, alter.NewColumn.Type,
                    alter.NewColumn.Default, alter.NewColumn.Comment, alter.NewColumn.Codec, alter.NewColumn.TtlExpression))])],
            RenameColumnOp rename => [compiler.CompileAlter(database, rename.TableName,
                [new RenameColumnAction(rename.OldName, rename.NewName)])],
            AddIndexOp addIdx => [compiler.CompileAlter(database, addIdx.TableName,
                [new AddIndexAction(addIdx.Index)])],
            DropIndexOp dropIdx => [compiler.CompileAlter(database, dropIdx.TableName,
                [new DropIndexAction(dropIdx.IndexName)])],
            AddProjectionOp addProj => [compiler.CompileAlter(database, addProj.TableName,
                [new AddProjectionAction(addProj.Projection)])],
            DropProjectionOp dropProj => [compiler.CompileAlter(database, dropProj.TableName,
                [new DropProjectionAction(dropProj.ProjectionName)])],
            ModifyOrderByOp modOrder => [compiler.CompileAlter(database, modOrder.TableName,
                [new ModifyOrderByAction(modOrder.NewOrderBy)])],
            ModifyTtlOp modTtl => [compiler.CompileAlter(database, modTtl.TableName,
                [new ModifyTtlAction(modTtl.NewTtl)])],
            ModifySettingOp modSetting => [compiler.CompileAlter(database, modSetting.TableName,
                [new ModifySettingAction(modSetting.Key, modSetting.Value)])],
            ResetSettingOp resetSetting => [compiler.CompileAlter(database, resetSetting.TableName,
                [new ResetSettingAction(resetSetting.Key)])],
            CreateMaterializedViewOp createMv => [compiler.CompileCreateMaterializedView(createMv.View, database)],
            DropMaterializedViewOp dropMv => [compiler.CompileDropMaterializedView(database, dropMv.ViewName)],
            AlterMaterializedViewOp alterMv => SafetyPolicy.OnlySelectChanged(alterMv)
                ? [compiler.CompileAlterMaterializedViewQuery(database, alterMv.ViewName, alterMv.NewView.SelectQuery)]
                : [compiler.CompileDropMaterializedView(database, alterMv.ViewName),
                   compiler.CompileCreateMaterializedView(alterMv.NewView, database)],
            CreateDictionaryOp createDict => [compiler.CompileCreateDictionary(createDict.Dictionary, database,
                orReplace: true)],
            DropDictionaryOp dropDict => [compiler.CompileDropDictionary(database, dropDict.DictionaryName)],
            ModifyColumnCommentOp commentCol => [compiler.CompileAlter(database, commentCol.TableName,
                [new CommentColumnAction(commentCol.ColumnName, commentCol.Comment ?? "")])],
            ModifyTableCommentOp commentTbl => [compiler.CompileAlter(database, commentTbl.TableName,
                [new CommentTableAction(commentTbl.Comment ?? "")])],
            UnsupportedEngineChangeOp unsupported => throw new NotSupportedException(
                $"Cannot alter {unsupported.Field} on table '{unsupported.TableName}' " +
                $"(current: '{unsupported.Current}', desired: '{unsupported.Desired}'). " +
                "This change requires a manual table rebuild."),
            RawSqlOp raw => [new RawSqlNode(raw.Sql)],
            _ => []
        };
    }

    private async Task ExecuteNonQueryAsync(string sql, CancellationToken ct)
    {
        if (_connection.State != ConnectionState.Open)
            await _connection.OpenAsync(ct);

        await using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
