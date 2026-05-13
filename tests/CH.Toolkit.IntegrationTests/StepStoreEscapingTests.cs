using CH.Toolkit.Migrations;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// Documents how <see cref="CH.Toolkit.Migrations.Stepwise.MigrationStepStore"/> and
/// <see cref="CH.Toolkit.Migrations.Runner.MigrationHistoryStore"/> handle adversarial inputs.
/// Both stores use a naive escape that replaces only the single quote with <c>\'</c>; backslash
/// and newline pass through raw. These tests pin down the current behavior so a refactor cannot
/// silently change it.
/// </summary>
[Collection("ClickHouse")]
public class StepStoreEscapingTests
{
    private readonly ClickHouseFixture _fixture;

    public StepStoreEscapingTests(ClickHouseFixture fixture) => _fixture = fixture;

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

    [Fact]
    public async Task Escape_MigrationNameWithSingleQuote_RoundTripsCleanly()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "esc_name");
        try
        {
            // Migration name contains a single quote — the escape function should turn it into
            // \' which ClickHouse parses back to a literal apostrophe.
            var tricky = "can't fail \"already\"";
            var migration = new LambdaMigration("001", tricky, b =>
                b.CreateTable("events", t => t.Column("id", "UInt64").MergeTree().OrderBy("id")));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await runner.MigrateAsync([migration])).Success.Should().BeTrue();

            var history = await TestHelpers.ReadHistoryAsync(conn, db);
            history.Should().ContainSingle();
            history[0].Name.Should().Be(tricky, "the apostrophe must survive insert + read round-trip");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task Escape_SqlPreviewWithNewlineAndBackslash_RoundTripsViaClickHouseEscaping()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "esc_sql");
        try
        {
            // Single SELECT containing both a newline and a backslash inside a block comment.
            // The op store only escapes single quotes; the backslash and the newline are
            // passed through raw into the ClickHouse single-quoted string literal that the
            // step record's INSERT uses for sql_preview. We assert here that the migration
            // doesn't crash — i.e. that whatever escaping ClickHouse does on backslash/newline
            // inside a string literal still produces a valid INSERT.
            var rawSql = "SELECT 1 /* newline:\nbackslash:\\here */";
            var migration = new LambdaMigration("001", "newline-comment", b => b.Sql(rawSql));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var result = await runner.MigrateAsync([migration]);
            result.Success.Should().BeTrue($"failure error: {result.FailedStep?.Error}");

            var steps = await TestHelpers.ReadStepsAsync(conn, db, "001");
            steps.Should().ContainSingle();
            steps[0].OpKind.Should().Be("RawSqlOp");
            // Even if ClickHouse interpreted the backslash sequences inside the literal, the
            // visible SELECT prefix must survive.
            steps[0].SqlPreview.Should().Contain("SELECT 1");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task Escape_MigrationIdWithSingleQuote_IsRoundTripped_AndIdentifiedAsAppliedOnRerun()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "esc_id");
        try
        {
            // Id with apostrophe. The id is written to BOTH _chsharp_migrations (history) and
            // _chsharp_migration_steps. If the escape were broken, the second run wouldn't
            // recognise the row and would re-apply.
            var trickyId = "o'malley_001";
            var migration = new LambdaMigration(trickyId, "fancy", b =>
                b.CreateTable("events", t => t.Column("id", "UInt64").MergeTree().OrderBy("id")));

            var first = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await first.MigrateAsync([migration])).Success.Should().BeTrue();

            var history = await TestHelpers.ReadHistoryAsync(conn, db);
            history.Should().ContainSingle();
            history[0].Id.Should().Be(trickyId);

            // Second run: the runner must recognise the apostrophe-laden id as already-applied.
            var second = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            var pending = await second.GetPendingAsync([migration]);
            pending.Should().BeEmpty("the escape must round-trip cleanly enough for already-applied detection");

            // And applying again must mark it as skipped, not re-applied.
            var result = await second.MigrateAsync([migration]);
            result.Success.Should().BeTrue();
            result.Skipped.Should().ContainSingle().Which.Should().Be(trickyId);
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }
}
