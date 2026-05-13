using CH.Toolkit.Migrations;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Migrations.Runner;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// Exercises the stepwise runner's partial-failure recovery across every recoverable op type.
/// Each test simulates the "DDL succeeded, step record write failed" race by pre-creating the
/// schema state out-of-band, then runs a migration whose first op matches. With idempotent
/// rendering (IF [NOT] EXISTS) the runner no-ops and records the step; for RENAME COLUMN
/// (which has no IF form) the runner relies on AlreadyAppliedDetector instead.
/// </summary>
[Collection("ClickHouse")]
public class StepwiseRecoveryMatrixTests
{
    private readonly ClickHouseFixture _fixture;

    public StepwiseRecoveryMatrixTests(ClickHouseFixture fixture) => _fixture = fixture;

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

    private static MigrationRunnerOptions PermissivePolicy(string db) =>
        new()
        {
            Database = db,
            SafetyPolicy = new SafetyPolicy
            {
                AllowDropTable = true,
                AllowDropColumn = true,
                AllowDropMaterializedView = true,
                AllowDropDictionary = true,
                AllowEngineChange = true,
                AllowTypeNarrowing = true
            }
        };

    // ───────────────────────────── CreateTable ─────────────────────────────

    [Fact]
    public async Task Recovery_CreateTable_WhenTableAlreadyExists_Resumes()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_ct");
        try
        {
            await TestHelpers.ExecuteAsync(conn,
                $"CREATE TABLE {db}.events (id UInt64, name String) ENGINE = MergeTree() ORDER BY id");

            var migration = new LambdaMigration("001", "create-events", b =>
                b.CreateTable("events", t => t
                    .Column("id", "UInt64")
                    .Column("name", "String")
                    .MergeTree()
                    .OrderBy("id")));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue();
            var steps = await TestHelpers.ReadStepsAsync(conn, db, "001");
            steps.Should().HaveCount(1);
            steps[0].OpKind.Should().Be("CreateTableOp");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    // ───────────────────────────── AddColumn ─────────────────────────────

    [Fact]
    public async Task Recovery_AddColumn_WhenColumnAlreadyExists_Resumes()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_ac");
        try
        {
            await TestHelpers.ExecuteAsync(conn,
                $"CREATE TABLE {db}.events (id UInt64, country String) ENGINE = MergeTree() ORDER BY id");

            var migration = new LambdaMigration("001", "add-country", b =>
                b.AddColumn("events", "country", "String"));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue();
            (await TestHelpers.ReadStepsAsync(conn, db, "001")).Should().HaveCount(1);
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    // ───────────────────────────── DropColumn ─────────────────────────────

    [Fact]
    public async Task Recovery_DropColumn_WhenColumnAlreadyDropped_Resumes()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_dc");
        try
        {
            // Table starts without 'country' — simulating that the DROP already ran.
            await TestHelpers.ExecuteAsync(conn,
                $"CREATE TABLE {db}.events (id UInt64) ENGINE = MergeTree() ORDER BY id");

            var migration = new LambdaMigration("001", "drop-country", b =>
                b.DropColumn("events", "country"));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _, PermissivePolicy(db));
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue();
            (await TestHelpers.ReadStepsAsync(conn, db, "001")).Should().HaveCount(1);
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    // ───────────────────────────── AddIndex ─────────────────────────────

    [Fact]
    public async Task Recovery_AddIndex_WhenIndexAlreadyExists_Resumes()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_ai");
        try
        {
            await TestHelpers.ExecuteAsync(conn,
                $"CREATE TABLE {db}.events (id UInt64, country String) ENGINE = MergeTree() ORDER BY id");
            await TestHelpers.ExecuteAsync(conn,
                $"ALTER TABLE {db}.events ADD INDEX idx_country country TYPE set(100) GRANULARITY 1");

            var migration = new LambdaMigration("001", "add-idx", b =>
                b.AddIndex("events", "idx_country", "country", "set(100)", 1));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue();
            (await TestHelpers.ReadStepsAsync(conn, db, "001")).Should().HaveCount(1);
            (await TestHelpers.IndexExistsAsync(conn, db, "events", "idx_country")).Should().BeTrue();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    // ───────────────────────────── DropIndex ─────────────────────────────

    [Fact]
    public async Task Recovery_DropIndex_WhenIndexAlreadyDropped_Resumes()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_di");
        try
        {
            // Create table without an index — simulating the DROP INDEX already ran.
            await TestHelpers.ExecuteAsync(conn,
                $"CREATE TABLE {db}.events (id UInt64, country String) ENGINE = MergeTree() ORDER BY id");

            var migration = new LambdaMigration("001", "drop-idx", b =>
                b.DropIndex("events", "idx_country"));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue();
            (await TestHelpers.ReadStepsAsync(conn, db, "001")).Should().HaveCount(1);
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    // ───────────────────────────── AddProjection ─────────────────────────────

    [Fact]
    public async Task Recovery_AddProjection_WhenProjectionAlreadyExists_Resumes()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_ap");
        try
        {
            await TestHelpers.ExecuteAsync(conn,
                $"CREATE TABLE {db}.events (id UInt64, country String) ENGINE = MergeTree() ORDER BY id");
            await TestHelpers.ExecuteAsync(conn,
                $"ALTER TABLE {db}.events ADD PROJECTION proj_country (SELECT country ORDER BY country)");

            var migration = new LambdaMigration("001", "add-proj", b =>
                b.AddProjection("events", "proj_country", "SELECT country ORDER BY country"));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue();
            (await TestHelpers.ReadStepsAsync(conn, db, "001")).Should().HaveCount(1);
            (await TestHelpers.ProjectionExistsAsync(conn, db, "events", "proj_country")).Should().BeTrue();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    // ───────────────────────────── DropProjection ─────────────────────────────

    [Fact]
    public async Task Recovery_DropProjection_WhenProjectionAlreadyDropped_Resumes()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_dp");
        try
        {
            await TestHelpers.ExecuteAsync(conn,
                $"CREATE TABLE {db}.events (id UInt64, country String) ENGINE = MergeTree() ORDER BY id");
            // No projection created — simulating the DROP already ran.

            var migration = new LambdaMigration("001", "drop-proj", b =>
                b.DropProjection("events", "proj_country"));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue();
            (await TestHelpers.ReadStepsAsync(conn, db, "001")).Should().HaveCount(1);
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    // ───────────────────────────── RenameColumn (detector-only) ─────────────────────────────

    [Fact]
    public async Task Recovery_RenameColumn_WhenSourceColumnGone_DetectorRecovers()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_rc");
        try
        {
            // Pre-rename the column out-of-band: target column 'iso_code' already exists,
            // source 'country_code' is gone. ClickHouse will error on RENAME with "no such
            // column"; AlreadyAppliedDetector recognises this pattern for RenameColumnOp.
            await TestHelpers.ExecuteAsync(conn,
                $"CREATE TABLE {db}.events (id UInt64, iso_code String) ENGINE = MergeTree() ORDER BY id");

            var migration = new LambdaMigration("001", "rename", b =>
                b.RenameColumn("events", "country_code", "iso_code"));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue("AlreadyAppliedDetector should swallow the missing-source-column error");
            (await TestHelpers.ReadStepsAsync(conn, db, "001")).Should().HaveCount(1);
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    // ───────────────────────────── CreateMaterializedView ─────────────────────────────

    [Fact]
    public async Task Recovery_CreateMaterializedView_WhenMvAlreadyExists_Resumes()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_cmv");
        try
        {
            // Migration owns both the source table and the MV — matches the working pattern
            // in MaterializedViewIntegrationTests. We then simulate the race by truncating the
            // bookkeeping tables and re-running, proving idempotent rendering tolerates the
            // existing MV.
            var migration = new LambdaMigration("001", "create-mv", b =>
            {
                b.CreateTable("events", t => t
                    .Column("id", "UInt64")
                    .Column("country", "String")
                    .MergeTree()
                    .OrderBy("id"));
                b.CreateMaterializedView("events_by_country",
                    // Qualifying the source table is required under the CH 25.3 new analyzer
                    // when the connection is bound to the `default` database.
                    $"SELECT country, count() AS n FROM {db}.events GROUP BY country",
                    mv => mv.Engine("SummingMergeTree").OrderBy("country"));
            });

            var runner1 = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var r1 = await runner1.MigrateAsync([migration]);
            r1.Success.Should().BeTrue($"first run should succeed; failed-step error: {r1.FailedStep?.Error}");
            (await TestHelpers.MaterializedViewExistsAsync(conn, db, "events_by_country")).Should().BeTrue();

            // Simulate the "DDL succeeded but bookkeeping failed" race.
            await TestHelpers.ExecuteAsync(conn, $"TRUNCATE TABLE {db}._chsharp_migration_steps");
            await TestHelpers.ExecuteAsync(conn, $"TRUNCATE TABLE {db}._chsharp_migrations");

            var runner2 = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner2.MigrateAsync([migration]);

            result.Success.Should().BeTrue("idempotent rendering lets CREATE TABLE/MV IF NOT EXISTS no-op cleanly");
            (await TestHelpers.ReadStepsAsync(conn, db, "001")).Should().HaveCount(2);
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    // ───────────────────────────── DropMaterializedView ─────────────────────────────

    [Fact]
    public async Task Recovery_DropMaterializedView_WhenMvAlreadyDropped_Resumes()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_dmv");
        try
        {
            await TestHelpers.ExecuteAsync(conn,
                $"CREATE TABLE {db}.events (id UInt64) ENGINE = MergeTree() ORDER BY id");
            // No MV created — simulating the DROP already ran.

            var migration = new LambdaMigration("001", "drop-mv", b =>
                b.DropMaterializedView("events_by_country"));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _, PermissivePolicy(db));
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue();
            (await TestHelpers.ReadStepsAsync(conn, db, "001")).Should().HaveCount(1);
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    // ───────────────────────────── CreateDictionary ─────────────────────────────

    [Fact]
    public async Task Recovery_CreateDictionary_WhenDictAlreadyExists_Resumes()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_cd");
        try
        {
            // Need a source table the dictionary can pull from.
            await TestHelpers.ExecuteAsync(conn,
                $"CREATE TABLE {db}.country_source (id UInt64, name String, code String) ENGINE = MergeTree() ORDER BY id");
            // Pre-create the dictionary out-of-band; the migration's CREATE OR REPLACE
            // DICTIONARY IF NOT EXISTS path then no-ops cleanly.
            await TestHelpers.ExecuteAsync(conn, $"""
                CREATE DICTIONARY {db}.country_dict
                (id UInt64, name String, code String)
                PRIMARY KEY id
                SOURCE(CLICKHOUSE(DB '{db}' TABLE 'country_source'))
                LIFETIME(MIN 0 MAX 300)
                LAYOUT(FLAT())
                """);

            var migration = new LambdaMigration("001", "create-dict", b =>
                b.CreateDictionary("country_dict", d => d
                    .PrimaryKey("id")
                    .Attribute("name", "String")
                    .Attribute("code", "String")
                    .SourceClickHouse(db, "country_source")
                    .Flat()
                    .Lifetime(0, 300)));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue();
            (await TestHelpers.ReadStepsAsync(conn, db, "001")).Should().HaveCount(1);
            (await TestHelpers.DictionaryExistsAsync(conn, db, "country_dict")).Should().BeTrue();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    // ───────────────────────────── DropDictionary ─────────────────────────────

    [Fact]
    public async Task Recovery_DropDictionary_WhenDictAlreadyDropped_Resumes()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_dd");
        try
        {
            // No dictionary created — simulating the DROP already ran.
            var migration = new LambdaMigration("001", "drop-dict", b =>
                b.DropDictionary("country_dict"));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _, PermissivePolicy(db));
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue();
            (await TestHelpers.ReadStepsAsync(conn, db, "001")).Should().HaveCount(1);
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }
}
