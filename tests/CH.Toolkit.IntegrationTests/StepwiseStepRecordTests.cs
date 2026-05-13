using CH.Toolkit.Migrations;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// Verifies the contents of <c>_chsharp_migration_steps</c> rows persisted by the stepwise
/// runner: checksum format, sql_preview truncation, applied_by audit format, applied_at
/// timestamp, and op_kind identifier matching the operation type name.
/// </summary>
[Collection("ClickHouse")]
public class StepwiseStepRecordTests
{
    private readonly ClickHouseFixture _fixture;

    public StepwiseStepRecordTests(ClickHouseFixture fixture) => _fixture = fixture;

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
    public async Task StepRecord_ChecksumIs64HexLowercase()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_hash");
        try
        {
            var migration = new LambdaMigration("001", "make-events", b =>
                b.CreateTable("events", t => t.Column("id", "UInt64").MergeTree().OrderBy("id")));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await runner.MigrateAsync([migration])).Success.Should().BeTrue();

            var steps = await TestHelpers.ReadStepsAsync(conn, db, "001");
            steps.Should().HaveCount(1);
            steps[0].OpChecksum.Should().MatchRegex("^[a-f0-9]{64}$",
                "SHA256 checksums are 64 lowercase hex characters");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task StepRecord_SqlPreviewTruncatesAt500Chars()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_long");
        try
        {
            // Compose a raw SQL op whose rendered form exceeds 500 chars. We use a long
            // comment so the SQL is technically valid (a no-op SELECT against system.one).
            var longComment = new string('x', 600);
            var migration = new LambdaMigration("001", "long-sql",
                b => b.Sql($"SELECT 1 /* {longComment} */ FROM system.one"));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await runner.MigrateAsync([migration])).Success.Should().BeTrue();

            var steps = await TestHelpers.ReadStepsAsync(conn, db, "001");
            steps[0].SqlPreview.Length.Should().Be(500, "the runner truncates sql_preview at 500 chars");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task StepRecord_SqlPreviewShortSqlNotTruncated()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_short");
        try
        {
            var migration = new LambdaMigration("001", "tiny", b => b.Sql("SELECT 1"));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await runner.MigrateAsync([migration])).Success.Should().BeTrue();

            var steps = await TestHelpers.ReadStepsAsync(conn, db, "001");
            steps[0].SqlPreview.Should().Be("SELECT 1");
            steps[0].SqlPreview.Length.Should().BeLessThan(500);
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task StepRecord_AppliedByContainsMachineNameAndProcessId()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_by");
        try
        {
            var migration = new LambdaMigration("001", "make-events", b =>
                b.CreateTable("events", t => t.Column("id", "UInt64").MergeTree().OrderBy("id")));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await runner.MigrateAsync([migration])).Success.Should().BeTrue();

            var steps = await TestHelpers.ReadStepsAsync(conn, db, "001");
            var expected = $"{Environment.MachineName}/{Environment.ProcessId}";
            steps[0].AppliedBy.Should().Be(expected);
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task StepRecord_AppliedAtIsRecentTimestamp()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_at");
        try
        {
            var before = DateTime.UtcNow;
            var migration = new LambdaMigration("001", "make-events", b =>
                b.CreateTable("events", t => t.Column("id", "UInt64").MergeTree().OrderBy("id")));

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await runner.MigrateAsync([migration])).Success.Should().BeTrue();
            var after = DateTime.UtcNow;

            var steps = await TestHelpers.ReadStepsAsync(conn, db, "001");
            // ClickHouse server may be in a different timezone than .NET — allow a wide
            // window (5 minutes either side) and just verify the value isn't wildly off.
            steps[0].AppliedAt.Should().BeAfter(before.AddMinutes(-5));
            steps[0].AppliedAt.Should().BeBefore(after.AddMinutes(5));
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task StepRecord_OpKindMatchesOperationTypeName()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rec_kind");
        try
        {
            var migration = new LambdaMigration("001", "many-kinds", b =>
            {
                b.CreateTable("events", t => t.Column("id", "UInt64").Column("name", "String").MergeTree().OrderBy("id"));
                b.AddColumn("events", "country", "String");
                b.AddIndex("events", "idx_c", "country", "set(100)", 1);
                b.Sql("SELECT 1");
            });

            var runner = TestHelpers.BuildStepwiseRunner(conn, db, out _);
            (await runner.MigrateAsync([migration])).Success.Should().BeTrue();

            var steps = await TestHelpers.ReadStepsAsync(conn, db, "001");
            steps.Should().HaveCount(4);
            steps[0].OpKind.Should().Be("CreateTableOp");
            steps[1].OpKind.Should().Be("AddColumnOp");
            steps[2].OpKind.Should().Be("AddIndexOp");
            steps[3].OpKind.Should().Be("RawSqlOp");
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }
}
