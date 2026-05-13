using CH.Toolkit.Migrations;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Migrations.Runner;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// Verifies migration hook invocation order and arguments across success, skip, failure, and
/// safety-policy-block code paths.
/// </summary>
[Collection("ClickHouse")]
public class StepwiseHookInvocationTests
{
    private readonly ClickHouseFixture _fixture;

    public StepwiseHookInvocationTests(ClickHouseFixture fixture) => _fixture = fixture;

    private sealed class LambdaMigration : MigrationBase
    {
        private readonly string _id;
        private readonly string _name;
        private readonly Action<MigrationBuilder> _up;
        public LambdaMigration(string id, string name, Action<MigrationBuilder> up)
        { _id = id; _name = name; _up = up; }
        public override string Id => _id;
        public override string Name => _name;
        public override void Migrate(MigrationBuilder b) => _up(b);
    }

    private sealed record HookEvent(string Phase, string? MigrationId, bool? Success);

    private sealed class RecordingHook : IMigrationHook
    {
        public List<HookEvent> Events { get; } = [];

        public Task BeforeAllAsync(IReadOnlyList<MigrationBase> pending, CancellationToken ct)
        {
            Events.Add(new HookEvent("BeforeAll", null, null));
            return Task.CompletedTask;
        }

        public Task BeforeMigrationAsync(MigrationBase migration, CancellationToken ct)
        {
            Events.Add(new HookEvent("BeforeMigration", migration.Id, null));
            return Task.CompletedTask;
        }

        public Task AfterMigrationAsync(MigrationBase migration, bool success, CancellationToken ct)
        {
            Events.Add(new HookEvent("AfterMigration", migration.Id, success));
            return Task.CompletedTask;
        }

        public Task AfterAllAsync(MigrationResult result, CancellationToken ct)
        {
            Events.Add(new HookEvent("AfterAll", null, result.Success));
            return Task.CompletedTask;
        }
    }

    private static LambdaMigration CreateTableMigration(string id, string tableName) =>
        new(id, tableName, b => b.CreateTable(tableName, t => t
            .Column("id", "UInt64")
            .MergeTree()
            .OrderBy("id")));

    [Fact]
    public async Task Hooks_SuccessfulRun_FireBeforeAll_BeforeMigration_AfterMigrationSuccess_AfterAll_InOrder()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "hook_ok");
        try
        {
            var hook = new RecordingHook();
            var options = new MigrationRunnerOptions { Database = db, Hooks = [hook] };

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _, options);
            var result = await runner.MigrateAsync([
                CreateTableMigration("001", "alpha"),
                CreateTableMigration("002", "bravo")
            ]);

            result.Success.Should().BeTrue();

            hook.Events.Should().Equal(
                new HookEvent("BeforeAll", null, null),
                new HookEvent("BeforeMigration", "001", null),
                new HookEvent("AfterMigration", "001", true),
                new HookEvent("BeforeMigration", "002", null),
                new HookEvent("AfterMigration", "002", true),
                new HookEvent("AfterAll", null, true));
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task Hooks_SkippedMigrations_DoNotFireMigrationLevelHooks_ButAfterAllStillFires()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "hook_skip");
        try
        {
            // Apply once to populate history.
            var firstRunner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            await firstRunner.MigrateAsync([CreateTableMigration("001", "alpha")]);

            // Re-run with hooks — m001 is already applied so it should be skipped without
            // BeforeMigration/AfterMigration firing for it.
            var hook = new RecordingHook();
            var options = new MigrationRunnerOptions { Database = db, Hooks = [hook] };
            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _, options);

            var result = await runner.MigrateAsync([CreateTableMigration("001", "alpha")]);

            result.Success.Should().BeTrue();
            result.Skipped.Should().ContainSingle().Which.Should().Be("001");

            // BeforeAll and AfterAll fire; nothing in between for the skipped migration.
            hook.Events.Should().Equal(
                new HookEvent("BeforeAll", null, null),
                new HookEvent("AfterAll", null, true));
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task Hooks_FailedMigration_FiresAfterMigrationFalse_AndAfterAllFailed()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "hook_fail");
        try
        {
            var hook = new RecordingHook();
            var options = new MigrationRunnerOptions { Database = db, Hooks = [hook] };
            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _, options);

            var bad = new LambdaMigration("001", "bad",
                b => b.Sql("CREATE TABLE bad (x NotAType) ENGINE = MergeTree() ORDER BY x"));
            var result = await runner.MigrateAsync([bad]);

            result.Success.Should().BeFalse();

            // BeforeAll → BeforeMigration → AfterMigration(false) → AfterAll(false).
            hook.Events.Should().Equal(
                new HookEvent("BeforeAll", null, null),
                new HookEvent("BeforeMigration", "001", null),
                new HookEvent("AfterMigration", "001", false),
                new HookEvent("AfterAll", null, false));
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task Hooks_SafetyPolicyBlock_FiresBeforeAllAndAfterAllOnly()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "hook_block");
        try
        {
            // Set up a table so DROP TABLE has a real target.
            var setup = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            await setup.MigrateAsync([CreateTableMigration("000", "doomed")]);

            var hook = new RecordingHook();
            // Default policy blocks DROP TABLE.
            var options = new MigrationRunnerOptions { Database = db, Hooks = [hook] };
            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _, options);

            var dropMigration = new LambdaMigration("001", "drop-doomed", b => b.DropTable("doomed"));
            var result = await runner.MigrateAsync([dropMigration]);

            result.Success.Should().BeFalse();

            // Safety policy short-circuits before BeforeMigration runs. AfterMigration
            // is also skipped (see StepwiseMigrationRunner.cs:105-123).
            hook.Events.Should().Equal(
                new HookEvent("BeforeAll", null, null),
                new HookEvent("AfterAll", null, false));

            // The doomed table still exists — the runner didn't issue the DROP.
            (await TestHelpers.TableExistsAsync(conn, db, "doomed")).Should().BeTrue();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task Hooks_MultipleHooks_AllFire_InRegistrationOrder()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "hook_multi");
        try
        {
            var hook1 = new RecordingHook();
            var hook2 = new RecordingHook();
            var options = new MigrationRunnerOptions { Database = db, Hooks = [hook1, hook2] };
            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _, options);

            await runner.MigrateAsync([CreateTableMigration("001", "t")]);

            // Both hooks see the same sequence.
            hook1.Events.Should().Equal(hook2.Events);
            hook1.Events.Select(e => e.Phase).Should().ContainInOrder(
                "BeforeAll", "BeforeMigration", "AfterMigration", "AfterAll");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }
}
