using System.Data.Common;
using CH.Toolkit.Migrations;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// Verifies the stepwise runner's migration-level and op-level ordering guarantees against a
/// real ClickHouse instance: migrations apply in ID order regardless of supply order, ops
/// within a migration apply in declaration order, failures halt subsequent migrations, and
/// partial-failure state is observable in <c>_chsharp_migration_steps</c>.
/// </summary>
[Collection("ClickHouse")]
public class StepwiseMigrationOrderingTests
{
    private readonly ClickHouseFixture _fixture;

    public StepwiseMigrationOrderingTests(ClickHouseFixture fixture) => _fixture = fixture;

    /// <summary>
    /// Inline migration parameterised by id/name and an Up() body. Avoids a proliferation of
    /// nested migration classes in this test file.
    /// </summary>
    private sealed class LambdaMigration : MigrationBase
    {
        private readonly string _id;
        private readonly string _name;
        private readonly Action<MigrationBuilder> _up;

        public LambdaMigration(string id, string name, Action<MigrationBuilder> up)
        {
            _id = id;
            _name = name;
            _up = up;
        }

        public override string Id => _id;
        public override string Name => _name;
        public override void Migrate(MigrationBuilder b) => _up(b);
    }

    private static LambdaMigration CreateTableMigration(string id, string tableName) =>
        new(id, tableName, b => b.CreateTable(tableName, t => t
            .Column("id", "UInt64")
            .Column("payload", "String")
            .MergeTree()
            .OrderBy("id")));

    [Fact]
    public async Task MigrateAsync_AppliesMigrationsInIdOrder_EvenWhenSuppliedReversed()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "order_id");
        try
        {
            var m1 = CreateTableMigration("20260101001", "alpha");
            var m2 = CreateTableMigration("20260101002", "bravo");
            var m3 = CreateTableMigration("20260101003", "charlie");

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            // Supply reversed; the runner must reorder by Id ascending.
            var result = await runner.MigrateAsync([m3, m1, m2]);

            result.Success.Should().BeTrue();
            result.Applied.Should().ContainInOrder("20260101001", "20260101002", "20260101003");

            var history = await TestHelpers.ReadHistoryAsync(conn, db);
            history.Select(h => h.Id).Should().ContainInOrder(
                "20260101001", "20260101002", "20260101003");
            // applied_at should be monotonically non-decreasing in the order migrations ran.
            history.Select(h => h.AppliedAt).Should().BeInAscendingOrder();
        }
        finally
        {
            await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}");
        }
    }

    [Fact]
    public async Task MigrateAsync_LexicographicOrdering_010ComesAfter002()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "order_lex");
        try
        {
            var m001 = CreateTableMigration("001", "t001");
            var m002 = CreateTableMigration("002", "t002");
            var m003 = CreateTableMigration("003", "t003");
            var m010 = CreateTableMigration("010", "t010");

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            // Supply in a non-lex order to prove the runner sorts.
            var result = await runner.MigrateAsync([m002, m010, m001, m003]);

            result.Success.Should().BeTrue();
            result.Applied.Should().ContainInOrder("001", "002", "003", "010");
        }
        finally
        {
            await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}");
        }
    }

    [Fact]
    public async Task MigrateAsync_OpsWithinMigration_ApplyInDeclarationOrder()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "order_ops");
        try
        {
            // One migration with 4 ops in this exact order: CreateTable → AddColumn(a) →
            // AddColumn(b) → AddIndex. The _chsharp_migration_steps rows must show step_index
            // 0..3 mapping to those op kinds in that sequence.
            var migration = new LambdaMigration("20260101001", "multi_op", b =>
            {
                b.CreateTable("events", t => t
                    .Column("id", "UInt64")
                    .Column("name", "String")
                    .MergeTree()
                    .OrderBy("id"));
                b.AddColumn("events", "country", "String");
                b.AddColumn("events", "user_agent", "String");
                b.AddIndex("events", "idx_country", "country", "set(100)", 1);
            });

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue();

            var steps = await TestHelpers.ReadStepsAsync(conn, db, "20260101001");
            steps.Should().HaveCount(4);
            steps[0].StepIndex.Should().Be(0);
            steps[0].OpKind.Should().Be("CreateTableOp");
            steps[1].StepIndex.Should().Be(1);
            steps[1].OpKind.Should().Be("AddColumnOp");
            steps[2].StepIndex.Should().Be(2);
            steps[2].OpKind.Should().Be("AddColumnOp");
            steps[3].StepIndex.Should().Be(3);
            steps[3].OpKind.Should().Be("AddIndexOp");
        }
        finally
        {
            await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}");
        }
    }

    [Fact]
    public async Task MigrateAsync_FailedMigration_HaltsSubsequent()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "order_halt");
        try
        {
            var good1 = CreateTableMigration("001", "first_good");
            // Invalid SQL: this migration must fail.
            var bad = new LambdaMigration("002", "bad",
                b => b.Sql("CREATE TABLE not_a_table (id NotARealType) ENGINE = MergeTree() ORDER BY id"));
            var good2 = CreateTableMigration("003", "would_be_third");

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([good1, bad, good2]);

            result.Success.Should().BeFalse();
            result.Applied.Should().ContainInOrder("001");
            result.Applied.Should().NotContain("003");

            // Tables: first_good exists; would_be_third does NOT (its migration never ran).
            (await TestHelpers.TableExistsAsync(conn, db, "first_good")).Should().BeTrue();
            (await TestHelpers.TableExistsAsync(conn, db, "would_be_third")).Should().BeFalse();

            // History: only the good first migration is recorded.
            var history = await TestHelpers.ReadHistoryAsync(conn, db);
            history.Should().HaveCount(1);
            history[0].Id.Should().Be("001");

            // FailedStep must point at the bad migration.
            result.FailedStep.Should().NotBeNull();
            result.FailedStep!.MigrationId.Should().Be("002");
        }
        finally
        {
            await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}");
        }
    }

    [Fact]
    public async Task MigrateAsync_FailedMigration_PriorOpsRetainStepRecords()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "order_partial");
        try
        {
            // Migration with 3 ops: 1 & 2 are valid, 3 is rigged to fail. After running we
            // expect 2 step rows present but NO history row for the migration.
            var migration = new LambdaMigration("20260101001", "partial", b =>
            {
                b.CreateTable("events", t => t
                    .Column("id", "UInt64")
                    .MergeTree()
                    .OrderBy("id"));
                b.AddColumn("events", "country", "String");
                b.Sql("ALTER TABLE events ADD COLUMN broken NotARealType");
            });

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeFalse();

            var steps = await TestHelpers.ReadStepsAsync(conn, db, "20260101001");
            steps.Should().HaveCount(2, "only the first two ops succeeded before the broken SQL failed");
            steps.Select(s => s.StepIndex).Should().BeEquivalentTo(new[] { 0, 1 });

            var history = await TestHelpers.ReadHistoryAsync(conn, db);
            history.Should().BeEmpty("partial migrations must not be marked as fully applied");
        }
        finally
        {
            await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}");
        }
    }

    [Fact]
    public async Task MigrateAsync_StepIndicesResetPerMigration()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "order_reset");
        try
        {
            var m1 = new LambdaMigration("001", "two_ops", b =>
            {
                b.CreateTable("alpha", t => t.Column("id", "UInt64").MergeTree().OrderBy("id"));
                b.AddColumn("alpha", "extra", "String");
            });
            var m2 = new LambdaMigration("002", "three_ops", b =>
            {
                b.CreateTable("bravo", t => t.Column("id", "UInt64").MergeTree().OrderBy("id"));
                b.AddColumn("bravo", "x", "String");
                b.AddColumn("bravo", "y", "String");
            });

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([m1, m2]);

            result.Success.Should().BeTrue();

            // Step indices restart at 0 per migration_id — they are not globally monotonic.
            var stepsM1 = await TestHelpers.ReadStepsAsync(conn, db, "001");
            stepsM1.Should().HaveCount(2);
            stepsM1.Select(s => s.StepIndex).Should().BeEquivalentTo(new[] { 0, 1 });

            var stepsM2 = await TestHelpers.ReadStepsAsync(conn, db, "002");
            stepsM2.Should().HaveCount(3);
            stepsM2.Select(s => s.StepIndex).Should().BeEquivalentTo(new[] { 0, 1, 2 });
        }
        finally
        {
            await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}");
        }
    }
}
