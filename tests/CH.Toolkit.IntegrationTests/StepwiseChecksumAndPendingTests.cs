using CH.Toolkit.Migrations;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// Verifies per-migration and per-step checksum behaviour, plus the GetPendingAsync and
/// ValidateAsync read-side APIs, against a real ClickHouse instance.
/// </summary>
[Collection("ClickHouse")]
public class StepwiseChecksumAndPendingTests
{
    private readonly ClickHouseFixture _fixture;

    public StepwiseChecksumAndPendingTests(ClickHouseFixture fixture) => _fixture = fixture;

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

    private static LambdaMigration CreateTableMigration(string id, string tableName) =>
        new(id, tableName, b => b.CreateTable(tableName, t => t
            .Column("id", "UInt64")
            .MergeTree()
            .OrderBy("id")));

    [Fact]
    public async Task PerMigrationChecksumDrift_AppliedMigrationModified_ReturnsSuccessFalse_NoFurtherMigrationsRun()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "drift_mig");
        try
        {
            // Apply v1.
            var v1 = new LambdaMigration("001", "events", b =>
                b.CreateTable("events", t => t.Column("id", "UInt64").MergeTree().OrderBy("id")));
            var firstRunner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await firstRunner.MigrateAsync([v1])).Success.Should().BeTrue();

            // v2 has the same Id but an altered Up() body. The migration-level checksum uses
            // op.ToString() — records' default ToString doesn't enumerate collection contents,
            // so column-only changes don't always drift the checksum. Appending a wholly new op
            // (an AddColumn here) reliably changes the stringified op list.
            var v2 = new LambdaMigration("001", "events", b =>
            {
                b.CreateTable("events", t => t.Column("id", "UInt64").MergeTree().OrderBy("id"));
                b.AddColumn("events", "extra", "String");
            });
            var followup = CreateTableMigration("002", "later");

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([v2, followup]);

            result.Success.Should().BeFalse();
            result.Error.Should().Contain("001").And.Contain("checksum");
            // The follow-up migration must NOT have run.
            (await TestHelpers.TableExistsAsync(conn, db, "later")).Should().BeFalse();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task PerStepChecksumDrift_StepRecordExistsButOpChanged_ThrowsChecksumMismatchException()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "drift_step");
        try
        {
            var migration = new LambdaMigration("001", "events", b =>
                b.CreateTable("events", t => t.Column("id", "UInt64").MergeTree().OrderBy("id")));

            // Apply once so step + history rows exist.
            var first = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await first.MigrateAsync([migration])).Success.Should().BeTrue();

            // Corrupt the step's checksum AND clear the history row so the runner re-enters the
            // op loop and discovers the mismatch.
            await TestHelpers.ExecuteAsync(conn,
                $"ALTER TABLE {db}._chsharp_migration_steps UPDATE op_checksum = 'deadbeef' WHERE step_index = 0 SETTINGS mutations_sync = 2");
            await TestHelpers.ExecuteAsync(conn, $"TRUNCATE TABLE {db}._chsharp_migrations");

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeFalse();
            result.FailedStep!.Error.Should().Contain("checksum", "the step-level mismatch error mentions checksums");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task GetPendingAsync_AllUnapplied_ReturnsAllInIdOrder()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "pending_all");
        try
        {
            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var pending = await runner.GetPendingAsync([
                CreateTableMigration("003", "c"),
                CreateTableMigration("001", "a"),
                CreateTableMigration("002", "b")
            ]);

            pending.Select(p => p.Id).Should().ContainInOrder("001", "002", "003");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task GetPendingAsync_AfterPartialMigrationFailure_StillReportsFailedMigrationAsPending()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "pending_part");
        try
        {
            var good = CreateTableMigration("001", "good");
            var bad = new LambdaMigration("002", "bad",
                b => b.Sql("CREATE TABLE bad (x NotAType) ENGINE = MergeTree() ORDER BY x"));

            var r1 = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await r1.MigrateAsync([good, bad])).Success.Should().BeFalse();

            // m002 has no history row (failed mid-flight) — it should still be pending.
            var r2 = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var pending = await r2.GetPendingAsync([good, bad]);

            pending.Should().ContainSingle();
            pending[0].Id.Should().Be("002");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task GetPendingAsync_AllApplied_ReturnsEmpty()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "pending_none");
        try
        {
            var m = CreateTableMigration("001", "events");
            var r1 = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await r1.MigrateAsync([m])).Success.Should().BeTrue();

            var r2 = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await r2.GetPendingAsync([m])).Should().BeEmpty();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task ValidateAsync_NoMismatches_ReturnsEmpty()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "validate_ok");
        try
        {
            var m = CreateTableMigration("001", "events");
            var r1 = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await r1.MigrateAsync([m])).Success.Should().BeTrue();

            var r2 = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await r2.ValidateAsync([m])).Should().BeEmpty();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task ValidateAsync_ModifiedAppliedMigration_ReturnsMismatchWithExpectedAndActual()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "validate_drift");
        try
        {
            var v1 = new LambdaMigration("001", "events", b =>
                b.CreateTable("events", t => t.Column("id", "UInt64").MergeTree().OrderBy("id")));

            var r1 = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await r1.MigrateAsync([v1])).Success.Should().BeTrue();

            var v2 = new LambdaMigration("001", "events", b =>
            {
                b.CreateTable("events", t => t.Column("id", "UInt64").MergeTree().OrderBy("id"));
                b.AddColumn("events", "extra", "String");
            });

            var r2 = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var mismatches = await r2.ValidateAsync([v2]);

            mismatches.Should().ContainSingle();
            mismatches[0].Id.Should().Be("001");
            mismatches[0].Expected.Should().NotBe(mismatches[0].Actual);
            mismatches[0].Expected.Should().MatchRegex("^[a-f0-9]{64}$");
            mismatches[0].Actual.Should().MatchRegex("^[a-f0-9]{64}$");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }
}
