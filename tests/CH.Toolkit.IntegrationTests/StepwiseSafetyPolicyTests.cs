using CH.Toolkit.Migrations;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Migrations.Runner;
using CH.Toolkit.Schema;
using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// Verifies that the default <see cref="SafetyPolicy"/> blocks destructive operations against
/// a real ClickHouse instance, and that <c>Allow*</c> flags relax the corresponding gates.
/// </summary>
[Collection("ClickHouse")]
public class StepwiseSafetyPolicyTests
{
    private readonly ClickHouseFixture _fixture;

    public StepwiseSafetyPolicyTests(ClickHouseFixture fixture) => _fixture = fixture;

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

    private static LambdaMigration CreateTableMigration(string id, string tableName, string colType = "UInt64") =>
        new(id, tableName, b => b.CreateTable(tableName, t => t
            .Column("id", "UInt64")
            .Column("payload", colType)
            .MergeTree()
            .OrderBy("id")));

    [Fact]
    public async Task SafetyPolicy_BlocksDropTable_ByDefault()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "sp_dt");
        try
        {
            var setup = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            await setup.MigrateAsync([CreateTableMigration("000", "doomed")]);

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var migration = new LambdaMigration("001", "drop", b => b.DropTable("doomed"));
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeFalse();
            result.FailedStep!.Error.Should().Contain("AllowDropTable",
                "the block reason should hint at the flag that would unblock it");
            (await TestHelpers.TableExistsAsync(conn, db, "doomed")).Should().BeTrue();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task SafetyPolicy_AllowDropTable_PermitsDrop()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "sp_atok");
        try
        {
            var setup = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            await setup.MigrateAsync([CreateTableMigration("000", "doomed")]);

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _, new MigrationRunnerOptions
            {
                Database = db,
                SafetyPolicy = new SafetyPolicy { AllowDropTable = true }
            });

            var migration = new LambdaMigration("001", "drop", b => b.DropTable("doomed"));
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue();
            (await TestHelpers.TableExistsAsync(conn, db, "doomed")).Should().BeFalse();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task SafetyPolicy_BlocksDropColumn_ByDefault()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "sp_dc");
        try
        {
            var setup = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            await setup.MigrateAsync([CreateTableMigration("000", "events", "String")]);

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var migration = new LambdaMigration("001", "drop-col", b => b.DropColumn("events", "payload"));
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeFalse();
            result.FailedStep!.Error.Should().Contain("AllowDropColumn");
            (await TestHelpers.ColumnExistsAsync(conn, db, "events", "payload")).Should().BeTrue();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task SafetyPolicy_BlocksTypeNarrowing_ByDefault()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "sp_narrow");
        try
        {
            var setup = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            await setup.MigrateAsync([CreateTableMigration("000", "events", "UInt64")]);

            // AlterColumn from UInt64 → UInt8 is type narrowing. The MigrationBuilder.AlterColumn
            // overload uses a placeholder old type and so can't trigger narrowing detection;
            // we inject a properly-typed AlterColumnOp via Custom() instead — mirroring what
            // SchemaDiffer would produce when introspecting the live table.
            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var migration = new LambdaMigration("001", "narrow", b =>
                b.Custom(new AlterColumnOp(
                    "events",
                    new ColumnSchema("payload", new ChUInt64()),
                    new ColumnSchema("payload", new ChUInt8()))));
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeFalse();
            result.FailedStep!.Error.Should().Contain("AllowTypeNarrowing");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task SafetyPolicy_MultipleBlocked_AllReasonsReported()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "sp_multi");
        try
        {
            var setup = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            await setup.MigrateAsync([CreateTableMigration("000", "events", "String")]);

            // One migration that triggers both DropColumn AND DropTable safety blocks.
            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var migration = new LambdaMigration("001", "multi-bad", b =>
            {
                b.DropColumn("events", "payload");
                b.DropTable("events");
            });

            var result = await runner.MigrateAsync([migration]);
            result.Success.Should().BeFalse();
            result.FailedStep!.Error.Should().Contain("AllowDropColumn");
            result.FailedStep.Error.Should().Contain("AllowDropTable");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }
}
