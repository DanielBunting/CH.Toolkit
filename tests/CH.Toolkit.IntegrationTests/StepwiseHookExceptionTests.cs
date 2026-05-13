using CH.Toolkit.Migrations;
using CH.Toolkit.Migrations.Runner;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// Locks down the runner's behaviour when a hook throws. Hook invocations in
/// <see cref="CH.Toolkit.Migrations.Stepwise.StepwiseMigrationRunner"/> are bare <c>await</c>
/// calls with no try/catch (lines 87, 121, 127, 151, 167, 174) — exceptions propagate. These
/// tests document the contract so a refactor cannot silently change it.
/// </summary>
[Collection("ClickHouse")]
public class StepwiseHookExceptionTests
{
    private readonly ClickHouseFixture _fixture;

    public StepwiseHookExceptionTests(ClickHouseFixture fixture) => _fixture = fixture;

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

    /// <summary>
    /// Hook that throws from one configured phase; tracks every invocation it gets a chance
    /// to record before failing.
    /// </summary>
    private sealed class ThrowingHook : IMigrationHook
    {
        public enum Phase { BeforeAll, BeforeMigration, AfterMigration, AfterAll }
        public List<string> Calls { get; } = [];
        public Phase ThrowFrom { get; init; }
        public string? ThrowOnMigrationId { get; init; }

        public Task BeforeAllAsync(IReadOnlyList<MigrationBase> pending, CancellationToken ct)
        {
            Calls.Add("BeforeAll");
            if (ThrowFrom == Phase.BeforeAll)
                throw new InvalidOperationException("BeforeAll deliberately throws");
            return Task.CompletedTask;
        }

        public Task BeforeMigrationAsync(MigrationBase migration, CancellationToken ct)
        {
            Calls.Add($"BeforeMigration:{migration.Id}");
            if (ThrowFrom == Phase.BeforeMigration && (ThrowOnMigrationId is null || ThrowOnMigrationId == migration.Id))
                throw new InvalidOperationException($"BeforeMigration deliberately throws for {migration.Id}");
            return Task.CompletedTask;
        }

        public Task AfterMigrationAsync(MigrationBase migration, bool success, CancellationToken ct)
        {
            Calls.Add($"AfterMigration:{migration.Id}:{success}");
            if (ThrowFrom == Phase.AfterMigration && (ThrowOnMigrationId is null || ThrowOnMigrationId == migration.Id))
                throw new InvalidOperationException($"AfterMigration deliberately throws for {migration.Id}");
            return Task.CompletedTask;
        }

        public Task AfterAllAsync(MigrationResult result, CancellationToken ct)
        {
            Calls.Add($"AfterAll:{result.Success}");
            if (ThrowFrom == Phase.AfterAll)
                throw new InvalidOperationException("AfterAll deliberately throws");
            return Task.CompletedTask;
        }
    }

    private static LambdaMigration CreateTableMigration(string id, string tableName) =>
        new(id, tableName, b => b.CreateTable(tableName, t => t
            .Column("id", "UInt64").MergeTree().OrderBy("id")));

    [Fact]
    public async Task BeforeAllHook_Throws_PropagatesException_LockReleases()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "hook_ex_ba");
        try
        {
            var hook = new ThrowingHook { ThrowFrom = ThrowingHook.Phase.BeforeAll };
            var options = new MigrationRunnerOptions { Database = db, Hooks = [hook] };
            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _, options);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => runner.MigrateAsync([CreateTableMigration("001", "alpha")]));

            // No migration should have applied — BeforeAll throws before any migration runs.
            (await TestHelpers.TableExistsAsync(conn, db, "alpha")).Should().BeFalse();
            (await TestHelpers.ReadHistoryAsync(conn, db)).Should().BeEmpty();

            // Critically, the lock must be released (finally block runs even on exception).
            // A fresh runner without a throwing hook must be able to acquire it.
            var clean = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await clean.MigrateAsync([CreateTableMigration("002", "released")]);
            result.Success.Should().BeTrue("the lock must have been released in the finally block");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task BeforeMigrationHook_ThrowsOnSecond_HaltsRun_FirstMigrationStillApplied()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "hook_ex_bm");
        try
        {
            var hook = new ThrowingHook
            {
                ThrowFrom = ThrowingHook.Phase.BeforeMigration,
                ThrowOnMigrationId = "002"
            };
            var options = new MigrationRunnerOptions { Database = db, Hooks = [hook] };
            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _, options);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => runner.MigrateAsync([
                    CreateTableMigration("001", "first"),
                    CreateTableMigration("002", "second")
                ]));

            // m001 already ran (its BeforeMigration hook did not throw); m002 never started.
            (await TestHelpers.TableExistsAsync(conn, db, "first")).Should().BeTrue(
                "m001 ran to completion before m002's BeforeMigration hook threw");
            (await TestHelpers.TableExistsAsync(conn, db, "second")).Should().BeFalse();

            var history = await TestHelpers.ReadHistoryAsync(conn, db);
            history.Should().ContainSingle().Which.Id.Should().Be("001");

            hook.Calls.Should().ContainInOrder(
                "BeforeAll",
                "BeforeMigration:001",
                "AfterMigration:001:True",
                "BeforeMigration:002");
            hook.Calls.Should().NotContain("AfterMigration:002:False",
                "the exception bypasses the success/fail hook for the migration that never started");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task AfterAllHook_Throws_AfterSuccessfulRun_DoesNotRollbackAppliedMigrations()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "hook_ex_aa");
        try
        {
            var hook = new ThrowingHook { ThrowFrom = ThrowingHook.Phase.AfterAll };
            var options = new MigrationRunnerOptions { Database = db, Hooks = [hook] };
            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _, options);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => runner.MigrateAsync([CreateTableMigration("001", "events")]));

            // The migration itself succeeded; AfterAll firing after the run can't un-apply it.
            (await TestHelpers.TableExistsAsync(conn, db, "events")).Should().BeTrue();
            (await TestHelpers.ReadHistoryAsync(conn, db)).Should().ContainSingle();

            // Lock must have been released (finally runs even when the hook throws).
            var clean = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await clean.GetPendingAsync([CreateTableMigration("001", "events")]))
                .Should().BeEmpty("re-attempt must observe m001 as already applied");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }
}
