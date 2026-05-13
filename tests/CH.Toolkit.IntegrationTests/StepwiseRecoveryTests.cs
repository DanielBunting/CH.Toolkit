using System.Data.Common;
using CH.Toolkit.Migrations;
using CH.Toolkit.Migrations.Runner;
using CH.Toolkit.Migrations.Stepwise;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// Headline integration tests for the stepwise runner's partial-failure recovery semantics.
/// Each test exercises a real ClickHouse instance via Testcontainers, deliberately causes a
/// mid-migration failure, and verifies the runner can resume cleanly on the next attempt.
/// </summary>
[Collection("ClickHouse")]
public class StepwiseRecoveryTests
{
    private readonly ClickHouseFixture _fixture;

    public StepwiseRecoveryTests(ClickHouseFixture fixture) => _fixture = fixture;

    /// <summary>
    /// A migration whose third op is rigged to fail when <see cref="ShouldFail"/> is true.
    /// On the second run with <see cref="ShouldFail"/> set to false, the failing op is
    /// replaced with a valid <c>AddColumn</c>, simulating the developer fixing the bad SQL.
    /// </summary>
    private class RecoveryMigration : MigrationBase
    {
        public static bool ShouldFail = true;
        public override string Id => "20260218010";
        public override string Name => "Recovery";

        public override void Migrate(MigrationBuilder b)
        {
            b.CreateTable("events", t => t
                .Column("id", "UInt64")
                .Column("name", "String")
                .MergeTree()
                .OrderBy("id"));
            b.AddColumn("events", "country", "String");
            if (ShouldFail)
                b.Sql("ALTER TABLE events ADD COLUMN definitely_not_a_real_type NotARealType");
            else
                b.AddColumn("events", "tags", "Array(String)");
        }
    }

    [Fact]
    public async Task PartialFailure_ResumesCleanlyOnRetry()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_recover_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");

        try
        {
            // ───── Phase 1: rigged to fail at step 2 ─────
            RecoveryMigration.ShouldFail = true;
            var runner1 = BuildRunner(conn, dbName);
            var phase1 = await runner1.MigrateAsync([new RecoveryMigration()]);

            phase1.Success.Should().BeFalse(
                "the third op contains invalid SQL and should make the migration abort");

            // The first two ops should have executed and been recorded.
            var stepsAfterPhase1 = await ReadStepsAsync(conn, dbName, "20260218010");
            stepsAfterPhase1.Should().HaveCount(2,
                "CreateTable + AddColumn(country) succeeded; the bad RawSql failed before recording");
            stepsAfterPhase1.Select(s => s.StepIndex).Should().BeEquivalentTo([0, 1]);

            // The migration row in the history table should NOT exist — partial migrations
            // are not marked as fully applied.
            var historyAfterPhase1 = await ReadHistoryAsync(conn, dbName);
            historyAfterPhase1.Should().BeEmpty();

            // The actual schema state matches the recorded partial state.
            (await ColumnExistsAsync(conn, dbName, "events", "country")).Should().BeTrue();
            (await ColumnExistsAsync(conn, dbName, "events", "tags")).Should().BeFalse();

            // ───── Phase 2: replace the bad op with a valid one and re-run ─────
            RecoveryMigration.ShouldFail = false;
            var runner2 = BuildRunner(conn, dbName);
            var phase2 = await runner2.MigrateAsync([new RecoveryMigration()]);

            phase2.Success.Should().BeTrue("the rigged failure has been replaced with a valid op");

            // All three steps should now be recorded — the runner should have skipped 0 and 1
            // (their per-step checksums match the records) and executed the new step 2.
            var stepsAfterPhase2 = await ReadStepsAsync(conn, dbName, "20260218010");
            stepsAfterPhase2.Should().HaveCount(3);

            // The migration row should now exist in history.
            var historyAfterPhase2 = await ReadHistoryAsync(conn, dbName);
            historyAfterPhase2.Should().HaveCount(1);
            historyAfterPhase2[0].id.Should().Be("20260218010");

            // The schema reflects the full migration: the new column has been added.
            (await ColumnExistsAsync(conn, dbName, "events", "tags")).Should().BeTrue();
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task IdempotentRendering_AllowsResumeWhenObjectAlreadyExists()
    {
        // Pre-populate the schema out-of-band, then run a migration whose first op is
        // CREATE TABLE for the same table. With idempotent rendering enabled, the runner's
        // CREATE TABLE IF NOT EXISTS is a no-op, the step is recorded, and the migration
        // completes successfully — proving the renderer's safety net works against a real DB.
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_idempotent_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");

        try
        {
            // Pre-create the table outside the migration system entirely.
            await ExecuteAsync(conn,
                $"CREATE TABLE {dbName}.events (id UInt64, name String) ENGINE = MergeTree() ORDER BY id");

            var runner = BuildRunner(conn, dbName);
            var result = await runner.MigrateAsync([new IdempotentMigration()]);

            result.Success.Should().BeTrue(
                "idempotent rendering means CREATE TABLE IF NOT EXISTS is a free no-op when the table already exists");

            var steps = await ReadStepsAsync(conn, dbName, "20260218020");
            steps.Should().HaveCount(1, "the CREATE TABLE step should have been recorded as applied");

            var history = await ReadHistoryAsync(conn, dbName);
            history.Should().HaveCount(1);
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    private class IdempotentMigration : MigrationBase
    {
        public override string Id => "20260218020";
        public override string Name => "Idempotent";

        public override void Migrate(MigrationBuilder b)
        {
            b.CreateTable("events", t => t
                .Column("id", "UInt64")
                .Column("name", "String")
                .MergeTree()
                .OrderBy("id"));
        }
    }

    // (Per-step checksum mismatch behaviour is exhaustively covered by unit tests in
    // tests/CH.Toolkit.Migrations.Tests/Stepwise/StepwiseMigrationRunnerTests.cs. No
    // integration-level test for it here — the unit tests fully exercise the failure path
    // with in-memory fakes and adding a Testcontainers-backed duplicate would be redundant.)

    // ────────────────────────────────── helpers ──────────────────────────────────

    private static StepwiseMigrationRunner BuildRunner(DbConnection conn, string dbName)
    {
        var historyStore = new MigrationHistoryStore(conn, dbName);
        var lockOptions = new MigrationLockOptions
        {
            PostInsertDelay = TimeSpan.FromMilliseconds(500),
            HeartbeatInterval = TimeSpan.FromSeconds(5)
        };
        var migrationLock = new MigrationLock(conn, dbName, lockOptions);
        var executor = new DbConnectionSqlExecutor(conn);
        var stepStore = new MigrationStepStore(conn, dbName);
        return new StepwiseMigrationRunner(
            executor, stepStore, historyStore, migrationLock,
            new MigrationRunnerOptions { Database = dbName });
    }

    private record StepRow(string MigrationId, int StepIndex, string OpKind, string OpChecksum);

    private static async Task<IReadOnlyList<StepRow>> ReadStepsAsync(DbConnection conn, string db, string migrationId)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT migration_id, step_index, op_kind, op_checksum
            FROM {db}._chsharp_migration_steps
            WHERE migration_id = '{migrationId}'
            ORDER BY step_index
            """;
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<StepRow>();
        while (await reader.ReadAsync())
        {
            rows.Add(new StepRow(
                reader.GetString(0),
                (int)reader.GetFieldValue<uint>(1),
                reader.GetString(2),
                reader.GetString(3)));
        }
        return rows;
    }

    private static async Task<IReadOnlyList<(string id, string name)>> ReadHistoryAsync(DbConnection conn, string db)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT id, name FROM {db}._chsharp_migrations ORDER BY id";
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<(string, string)>();
        while (await reader.ReadAsync())
            rows.Add((reader.GetString(0), reader.GetString(1)));
        return rows;
    }

    private static async Task<bool> ColumnExistsAsync(DbConnection conn, string db, string table, string column)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            $"SELECT count() FROM system.columns WHERE database = '{db}' AND table = '{table}' AND name = '{column}'";
        var result = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(result) > 0;
    }

    private static async Task ExecuteAsync(DbConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }
}
