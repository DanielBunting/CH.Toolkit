using Microsoft.Extensions.Logging.Abstractions;
using CH.Toolkit.Migrations;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Migrations.Runner;
using CH.Toolkit.Migrations.Stepwise;
using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Migrations.Tests.Stepwise;

/// <summary>
/// Unit tests for the stepwise execution loop. Drives
/// <see cref="StepwiseMigrationRunner.ApplyOpsStepwiseCoreAsync"/> directly with in-memory
/// fakes for <see cref="ISqlExecutor"/> and <see cref="IMigrationStepStore"/> so the resume
/// semantics can be verified without spinning up Testcontainers.
/// </summary>
public class StepwiseMigrationRunnerTests
{
    private const string Db = "test_db";
    private const string MigrationId = "20260101000000";

    private readonly DdlCompiler _compiler = new(new DdlOptions());
    private readonly ClickHouseSqlRenderer _renderer = new(new ClickHouseRendererOptions { Idempotent = true });

    // ─────────────────────────────────────── Happy path ───────────────────────────────────────

    [Fact]
    public async Task ApplyOps_HappyPath_ExecutesAndRecordsAllSteps()
    {
        var executor = new RecordingExecutor();
        var stepStore = new InMemoryStepStore();
        var ops = ThreeOpMigration();

        await StepwiseMigrationRunner.ApplyOpsStepwiseCoreAsync(
            MigrationId, ops, executor, stepStore,
            _compiler, _renderer, Db, [], NullLogger.Instance, default);

        executor.Executed.Should().HaveCount(3);
        var recorded = await stepStore.GetAppliedStepsAsync(MigrationId, default);
        recorded.Should().HaveCount(3);
        recorded.Keys.Should().BeEquivalentTo([0, 1, 2]);
        recorded[0].OpKind.Should().Be(nameof(CreateTableOp));
        recorded[1].OpKind.Should().Be(nameof(AddColumnOp));
        recorded[2].OpKind.Should().Be(nameof(AddIndexOp));
    }

    // ────────────────────────────────── Skip already-applied ──────────────────────────────────

    [Fact]
    public async Task ApplyOps_StepAlreadyRecordedWithMatchingChecksum_SkipsExecution()
    {
        var executor = new RecordingExecutor();
        var stepStore = new InMemoryStepStore();
        var ops = ThreeOpMigration();

        // Pre-populate steps 0 and 1 with their actual checksums.
        var step0Sql = RenderOp(ops[0]);
        var step1Sql = RenderOp(ops[1]);
        await stepStore.RecordAsync(
            MakeStep(0, nameof(CreateTableOp), Sha256(step0Sql), step0Sql), default);
        await stepStore.RecordAsync(
            MakeStep(1, nameof(AddColumnOp), Sha256(step1Sql), step1Sql), default);

        await StepwiseMigrationRunner.ApplyOpsStepwiseCoreAsync(
            MigrationId, ops, executor, stepStore,
            _compiler, _renderer, Db, [], NullLogger.Instance, default);

        // Only step 2 should have been executed; 0 and 1 were skipped via the records.
        executor.Executed.Should().HaveCount(1);
        var recorded = await stepStore.GetAppliedStepsAsync(MigrationId, default);
        recorded.Should().HaveCount(3);
    }

    // ───────────────────────────── Resume from partial failure ─────────────────────────────

    [Fact]
    public async Task ApplyOps_PartialFailureThenRetry_ResumesAtFailedStep()
    {
        var stepStore = new InMemoryStepStore();
        var ops = ThreeOpMigration();

        // Phase 1: executor throws on the 3rd call (step index 2).
        var phase1Executor = new RecordingExecutor { ThrowOnNthCall = 3, ThrownError = new InvalidOperationException("boom") };
        var phase1Failure = await Record.ExceptionAsync(() =>
            StepwiseMigrationRunner.ApplyOpsStepwiseCoreAsync(
                MigrationId, ops, phase1Executor, stepStore,
                _compiler, _renderer, Db, [], NullLogger.Instance, default));

        phase1Failure.Should().BeOfType<InvalidOperationException>();
        phase1Executor.Executed.Should().HaveCount(3);  // attempted all three, third threw
        var afterPhase1 = await stepStore.GetAppliedStepsAsync(MigrationId, default);
        afterPhase1.Should().HaveCount(2);              // only steps 0 and 1 were recorded
        afterPhase1.Keys.Should().BeEquivalentTo([0, 1]);

        // Phase 2: re-run with a healthy executor. Steps 0,1 should be skipped, only step 2 executed.
        var phase2Executor = new RecordingExecutor();
        await StepwiseMigrationRunner.ApplyOpsStepwiseCoreAsync(
            MigrationId, ops, phase2Executor, stepStore,
            _compiler, _renderer, Db, [], NullLogger.Instance, default);

        phase2Executor.Executed.Should().HaveCount(1);
        var afterPhase2 = await stepStore.GetAppliedStepsAsync(MigrationId, default);
        afterPhase2.Should().HaveCount(3);
    }

    // ─────────────────────────────────── Checksum mismatch ───────────────────────────────────

    [Fact]
    public async Task ApplyOps_StepRecordedWithDifferentChecksum_ThrowsMismatchException()
    {
        var executor = new RecordingExecutor();
        var stepStore = new InMemoryStepStore();
        var ops = ThreeOpMigration();

        // Pre-populate step 0 with a deliberately wrong checksum.
        await stepStore.RecordAsync(
            MakeStep(0, nameof(CreateTableOp), "deadbeef", "old SQL"), default);

        var ex = await Record.ExceptionAsync(() =>
            StepwiseMigrationRunner.ApplyOpsStepwiseCoreAsync(
                MigrationId, ops, executor, stepStore,
                _compiler, _renderer, Db, [], NullLogger.Instance, default));

        ex.Should().BeOfType<MigrationStepChecksumMismatchException>();
        var typed = (MigrationStepChecksumMismatchException)ex!;
        typed.MigrationId.Should().Be(MigrationId);
        typed.StepIndex.Should().Be(0);
        typed.ExpectedChecksum.Should().Be("deadbeef");
        typed.ActualChecksum.Should().NotBe("deadbeef");
        typed.Message.Should().Contain(MigrationId);
        typed.Message.Should().Contain("deadbeef");

        // Nothing should have been executed.
        executor.Executed.Should().BeEmpty();
    }

    // ────────────────────────────── Benign already-applied recovery ──────────────────────────────

    [Fact]
    public async Task ApplyOps_ExecutorThrowsAlreadyExists_RunnerRecoversAndRecords()
    {
        // Simulates the race where a DDL succeeded on a previous attempt but the runner
        // crashed before recording the step. On retry, idempotent rendering would normally
        // make the re-execute a no-op, but for this test we have the executor throw the
        // ClickHouse "already exists" error to verify the AlreadyAppliedDetector path.
        var executor = new RecordingExecutor
        {
            ThrowOnNthCall = 1,
            ThrownError = new InvalidOperationException("Code: 57. DB::Exception: Table test_db.events already exists.")
        };
        var stepStore = new InMemoryStepStore();
        var ops = new SchemaOperation[] { new CreateTableOp(MakeTable("events")) };

        await StepwiseMigrationRunner.ApplyOpsStepwiseCoreAsync(
            MigrationId, ops, executor, stepStore,
            _compiler, _renderer, Db, [], NullLogger.Instance, default);

        executor.Executed.Should().HaveCount(1);  // execution was attempted
        var recorded = await stepStore.GetAppliedStepsAsync(MigrationId, default);
        recorded.Should().HaveCount(1);            // and the step IS recorded despite the error
        recorded[0].OpKind.Should().Be(nameof(CreateTableOp));
    }

    // ────────────────────────────── Non-recoverable error propagates ──────────────────────────────

    [Fact]
    public async Task ApplyOps_ExecutorThrowsUnrelatedError_PropagatesAndDoesNotRecord()
    {
        var executor = new RecordingExecutor
        {
            ThrowOnNthCall = 2,
            ThrownError = new InvalidOperationException("Code: 999. Some unrelated transient failure")
        };
        var stepStore = new InMemoryStepStore();
        var ops = ThreeOpMigration();

        var ex = await Record.ExceptionAsync(() =>
            StepwiseMigrationRunner.ApplyOpsStepwiseCoreAsync(
                MigrationId, ops, executor, stepStore,
                _compiler, _renderer, Db, [], NullLogger.Instance, default));

        ex.Should().BeOfType<InvalidOperationException>();
        ex!.Message.Should().Contain("transient failure");

        // Step 0 was recorded; step 1 failed before record.
        var recorded = await stepStore.GetAppliedStepsAsync(MigrationId, default);
        recorded.Should().HaveCount(1);
        recorded.Keys.Should().BeEquivalentTo([0]);
    }

    // ─────────────────────────── Idempotent rendering is in effect ───────────────────────────

    [Fact]
    public async Task ApplyOps_AddColumnOp_RendersWithIfNotExists()
    {
        var executor = new RecordingExecutor();
        var stepStore = new InMemoryStepStore();
        var ops = new SchemaOperation[]
        {
            new AddColumnOp("events", new ColumnSchema("country", new ChString()))
        };

        await StepwiseMigrationRunner.ApplyOpsStepwiseCoreAsync(
            MigrationId, ops, executor, stepStore,
            _compiler, _renderer, Db, [], NullLogger.Instance, default);

        executor.Executed.Should().HaveCount(1);
        executor.Executed[0].Should().Contain("ADD COLUMN IF NOT EXISTS country String");
    }

    [Fact]
    public async Task ApplyOps_DropColumnOp_RendersWithIfExists()
    {
        var executor = new RecordingExecutor();
        var stepStore = new InMemoryStepStore();
        var ops = new SchemaOperation[] { new DropColumnOp("events", "country") };

        await StepwiseMigrationRunner.ApplyOpsStepwiseCoreAsync(
            MigrationId, ops, executor, stepStore,
            _compiler, _renderer, Db, [], NullLogger.Instance, default);

        executor.Executed[0].Should().Contain("DROP COLUMN IF EXISTS country");
    }

    // ───────────────────────────────── Helpers / fakes ─────────────────────────────────

    private string RenderOp(SchemaOperation op)
    {
        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, Db);
        return string.Join(";\n", nodes.Select(_renderer.Render));
    }

    private static string Sha256(string s)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(s));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static AppliedStep MakeStep(int index, string opKind, string checksum, string sqlPreview) =>
        new(MigrationId, index, opKind, checksum, sqlPreview, DateTime.UtcNow, "test/0");

    private static TableSchema MakeTable(string name) =>
        new(name,
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"]));

    private static IReadOnlyList<SchemaOperation> ThreeOpMigration() =>
    [
        new CreateTableOp(MakeTable("events")),
        new AddColumnOp("events", new ColumnSchema("name", new ChString())),
        new AddIndexOp("events", new SkippingIndexDef("idx_name", "name", "bloom_filter(0.01)", 4)),
    ];

    private sealed class RecordingExecutor : ISqlExecutor
    {
        public List<string> Executed { get; } = [];
        public int ThrowOnNthCall { get; set; }   // 1-based; 0 = never
        public Exception? ThrownError { get; set; }

        public Task ExecuteAsync(string sql, CancellationToken ct)
        {
            Executed.Add(sql);
            if (ThrowOnNthCall > 0 && Executed.Count == ThrowOnNthCall && ThrownError is not null)
                throw ThrownError;
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryStepStore : IMigrationStepStore
    {
        private readonly Dictionary<string, Dictionary<int, AppliedStep>> _data = new(StringComparer.Ordinal);

        public Task InitializeAsync(CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyDictionary<int, AppliedStep>> GetAppliedStepsAsync(string migrationId, CancellationToken ct)
        {
            if (_data.TryGetValue(migrationId, out var inner))
                return Task.FromResult<IReadOnlyDictionary<int, AppliedStep>>(new Dictionary<int, AppliedStep>(inner));
            return Task.FromResult<IReadOnlyDictionary<int, AppliedStep>>(new Dictionary<int, AppliedStep>());
        }

        public Task RecordAsync(AppliedStep step, CancellationToken ct)
        {
            if (!_data.TryGetValue(step.MigrationId, out var inner))
            {
                inner = [];
                _data[step.MigrationId] = inner;
            }
            inner[step.StepIndex] = step;
            return Task.CompletedTask;
        }
    }
}
