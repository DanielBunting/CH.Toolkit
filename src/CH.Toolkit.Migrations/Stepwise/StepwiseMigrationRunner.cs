using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Migrations.Runner;

namespace CH.Toolkit.Migrations.Stepwise;

/// <summary>
/// Executes migrations one operation at a time, persisting per-step progress in
/// <c>_chsharp_migration_steps</c> so that any partial-failure state can be resumed cleanly
/// on the next run. Combined with idempotent SQL rendering, the runner can recover from any
/// crash point including the rare race where a DDL succeeds but the per-step record write fails.
/// </summary>
/// <remarks>
/// This is the only migration runner shipped by CH.Toolkit. The previous batch-mode
/// <c>MigrationRunner</c> has been removed; this runner is a behavioural superset and exposes
/// the same public surface (<see cref="MigrateAsync"/>, <see cref="GetPendingAsync"/>,
/// <see cref="ValidateAsync"/>) so callers can switch over with a one-line change to the
/// constructor.
/// </remarks>
public sealed class StepwiseMigrationRunner
{
    private readonly ISqlExecutor _executor;
    private readonly IMigrationStepStore _stepStore;
    private readonly MigrationHistoryStore _historyStore;
    private readonly MigrationLock _lock;
    private readonly MigrationRunnerOptions _options;
    private readonly DdlCompiler _compiler;
    private readonly ClickHouseSqlRenderer _renderer;
    private readonly ILogger<StepwiseMigrationRunner> _logger;

    internal StepwiseMigrationRunner(
        ISqlExecutor executor,
        IMigrationStepStore stepStore,
        MigrationHistoryStore historyStore,
        MigrationLock migrationLock,
        MigrationRunnerOptions options,
        ILoggerFactory? loggerFactory = null)
    {
        _executor = executor;
        _stepStore = stepStore;
        _historyStore = historyStore;
        _lock = migrationLock;
        _options = options;
        _compiler = new DdlCompiler(options.DdlOptions);
        _renderer = new ClickHouseSqlRenderer(new ClickHouseRendererOptions { Idempotent = true });
        _logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<StepwiseMigrationRunner>();
    }

    public async Task<MigrationResult> MigrateAsync(
        IReadOnlyList<MigrationBase> migrations,
        CancellationToken ct = default)
    {
        await _historyStore.InitializeAsync(ct);
        await _stepStore.InitializeAsync(ct);
        await _lock.AcquireAsync(ct);

        try
        {
            var applied = await _historyStore.GetAppliedAsync(ct);
            var appliedIds = applied.ToDictionary(a => a.Id);

            // Migration-level checksum validation: detect bodies edited after they were applied.
            var mismatches = ValidateChecksums(migrations, appliedIds);
            if (mismatches.Count > 0)
            {
                var msg = string.Join("; ", mismatches.Select(m =>
                    $"Migration '{m.Id}' checksum mismatch: expected {m.Expected}, got {m.Actual}"));
                _logger.LogWarning("Checksum mismatch detected: {Message}", msg);
                return new MigrationResult([], [], false, msg);
            }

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
                    _logger.LogInformation(
                        "Skipping already-applied migration {MigrationId} ({MigrationName})",
                        migration.Id, migration.Name);
                    skippedList.Add(migration.Id);
                    steps.Add(new StepResult(migration.Id, migration.Name, StepStatus.Skipped));
                    continue;
                }

                var builder = new MigrationBuilder();
                migration.Migrate(builder);
                var ops = builder.Operations;

                // Safety policy validation
                var blocked = _options.SafetyPolicy.Validate(ops);
                if (blocked.Count > 0)
                {
                    var reasons = string.Join("; ", blocked.Select(b => b.Reason));
                    _logger.LogError(
                        "Migration {MigrationId} blocked by safety policy: {Reasons}",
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
                    await ApplyOpsStepwiseAsync(migration, ops, ct);

                    // Migration fully applied — write the history row.
                    var migrationChecksum = MigrationOperationCompiler.ComputeChecksum(migration);
                    await _historyStore.RecordAsync(
                        new AppliedMigration(migration.Id, migration.Name, migrationChecksum, DateTime.UtcNow), ct);

                    _logger.LogInformation(
                        "Applied migration {MigrationId} ({MigrationName})",
                        migration.Id, migration.Name);
                    appliedList.Add(migration.Id);
                    steps.Add(new StepResult(migration.Id, migration.Name, StepStatus.Applied));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex,
                        "Migration {MigrationId} ({MigrationName}) failed",
                        migration.Id, migration.Name);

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
            await _lock.DisposeAsync();
        }
    }

    /// <summary>
    /// Applies a migration's ops one step at a time, recording per-step progress so the
    /// migration can be resumed cleanly from a partial-failure state. Instance method —
    /// delegates to <see cref="ApplyOpsStepwiseCoreAsync"/> with this runner's wired-up
    /// dependencies.
    /// </summary>
    private Task ApplyOpsStepwiseAsync(
        MigrationBase migration,
        IReadOnlyList<SchemaOperation> ops,
        CancellationToken ct) =>
        ApplyOpsStepwiseCoreAsync(
            migrationId: migration.Id,
            ops: ops,
            executor: _executor,
            stepStore: _stepStore,
            compiler: _compiler,
            renderer: _renderer,
            database: _options.Database,
            customHandlers: _options.CustomOperationHandlers,
            logger: _logger,
            ct: ct);

    /// <summary>
    /// Pure stepwise execution loop. Takes every dependency by parameter so unit tests can
    /// drive it with in-memory fakes for <see cref="ISqlExecutor"/> and
    /// <see cref="IMigrationStepStore"/> without needing a real <c>DbConnection</c>,
    /// <see cref="Runner.MigrationHistoryStore"/>, or <see cref="Runner.MigrationLock"/>.
    /// </summary>
    internal static async Task ApplyOpsStepwiseCoreAsync(
        string migrationId,
        IReadOnlyList<SchemaOperation> ops,
        ISqlExecutor executor,
        IMigrationStepStore stepStore,
        DdlCompiler compiler,
        ClickHouseSqlRenderer renderer,
        string database,
        IReadOnlyList<ICustomOperationHandler> customHandlers,
        ILogger logger,
        CancellationToken ct)
    {
        var appliedSteps = await stepStore.GetAppliedStepsAsync(migrationId, ct);

        for (var i = 0; i < ops.Count; i++)
        {
            var op = ops[i];
            var sqlStatements = MigrationOperationCompiler.CompileToSql(
                op, compiler, renderer, database, customHandlers);
            var sql = string.Join(";\n", sqlStatements);
            var checksum = ComputeSqlChecksum(sql);

            if (appliedSteps.TryGetValue(i, out var prior))
            {
                if (prior.OpChecksum != checksum)
                    throw new MigrationStepChecksumMismatchException(
                        migrationId, i, prior.OpChecksum, checksum);

                logger.LogDebug(
                    "Step {Index}/{Total} of {MigrationId} already applied — skipping ({OpKind})",
                    i + 1, ops.Count, migrationId, op.GetType().Name);
                continue;
            }

            logger.LogInformation(
                "Applying step {Index}/{Total} of {MigrationId}: {OpKind}",
                i + 1, ops.Count, migrationId, op.GetType().Name);

            try
            {
                foreach (var statement in sqlStatements)
                {
                    logger.LogDebug("Executing SQL: {Sql}", statement);
                    await executor.ExecuteAsync(statement, ct);
                }
            }
            catch (Exception ex) when (AlreadyAppliedDetector.IsBenignAlreadyAppliedError(ex, op))
            {
                // The DDL ran on a previous attempt that crashed before we recorded the step.
                // The op is one we expect to be idempotent, and the error matches a known
                // "already applied" pattern — treat as a successful resume and proceed to record.
                logger.LogWarning(
                    ex,
                    "Step {Index} of {MigrationId} reports already-applied (recovered from prior partial run): {OpKind}",
                    i, migrationId, op.GetType().Name);
            }

            var record = new AppliedStep(
                MigrationId: migrationId,
                StepIndex: i,
                OpKind: op.GetType().Name,
                OpChecksum: checksum,
                SqlPreview: sql.Length > 500 ? sql[..500] : sql,
                AppliedAt: DateTime.UtcNow,
                AppliedBy: $"{Environment.MachineName}/{Environment.ProcessId}");
            await stepStore.RecordAsync(record, ct);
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
            .Select(m => new MigrationInfo(m.Id, m.Name, MigrationOperationCompiler.ComputeChecksum(m)))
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
                var currentChecksum = MigrationOperationCompiler.ComputeChecksum(migration);
                if (currentChecksum != existing.Checksum)
                    mismatches.Add(new ChecksumMismatch(migration.Id, existing.Checksum, currentChecksum));
            }
        }
        return mismatches;
    }

    private static string ComputeSqlChecksum(string sql)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(sql));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
