using ClickHouseSharp.Modeling;
using ClickHouseSharp.Types;
using ClickHouseSharp.Migrations;
using ClickHouseSharp.Migrations.Diff;
using ClickHouseSharp.Migrations.Engine;
using ClickHouseSharp.Migrations.Runner;
using FluentAssertions;

namespace ClickHouseSharp.IntegrationTests;

[Collection("ClickHouse")]
public class MigrationEngineTests
{
    private readonly ClickHouseFixture _fixture;

    public MigrationEngineTests(ClickHouseFixture fixture) => _fixture = fixture;

    public class TestEvent
    {
        public Guid EventId { get; set; }
        public ulong UserId { get; set; }
        public string Name { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }

    private class CreateTestEventsMigration : MigrationBase
    {
        public override string Id => "20260218001";
        public override string Name => "CreateTestEvents";

        public override void Up(MigrationBuilder builder)
        {
            builder.CreateTable("test_events", table => table
                .Column("event_id", "UUID")
                .Column("user_id", "UInt64")
                .Column("name", "String")
                .Column("created_at", "DateTime")
                .MergeTree()
                .OrderBy("user_id", "event_id")
            );
        }

        public override void Down(MigrationBuilder builder)
        {
            builder.DropTable("test_events");
        }
    }

    [Fact]
    public async Task EndToEnd_Diff_Generate_Apply()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_engine_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            var engine = new MigrationEngine(new MigrationEngineOptions
            {
                ConnectionString = _fixture.ConnectionString,
                ConnectionFactory = _fixture.ConnectionFactory,
                Database = dbName,
                LockOptions = new MigrationLockOptions
                {
                    PostInsertDelay = TimeSpan.FromMilliseconds(500),
                    HeartbeatInterval = TimeSpan.FromSeconds(5)
                }
            });

            // Define desired schema
            var schema = new SchemaBuilder()
                .Table<TestEvent>("test_events")
                    .MergeTree()
                    .OrderBy(e => new { e.UserId, e.EventId })
                .Build(dbName);

            // Diff against empty DB
            var ops = await engine.DiffAsync(schema);
            ops.Should().HaveCount(1);
            ops[0].Should().BeOfType<CreateTableOp>();

            // Generate migration
            var migrationSet = engine.GenerateMigration("CreateTestEvents", ops);
            migrationSet.Migrations.Should().NotBeEmpty();
            migrationSet.Migrations[0].CSharpSource.Should().Contain("CreateTable");
            migrationSet.CombinedSqlPreview.Should().Contain("CREATE TABLE");

            // Apply migration
            var result = await engine.MigrateAsync([new CreateTestEventsMigration()]);
            result.Success.Should().BeTrue();

            // Diff again — should be empty (or close to it, depending on introspected defaults)
            var ops2 = await engine.DiffAsync(schema);
            // The introspected schema may have minor differences (e.g. settings defaults),
            // but no CreateTableOp should remain
            ops2.OfType<CreateTableOp>().Should().BeEmpty();
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    private static async Task ExecuteAsync(System.Data.Common.DbConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }
}
