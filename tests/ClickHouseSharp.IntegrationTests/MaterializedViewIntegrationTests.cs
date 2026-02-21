using ClickHouseSharp.Introspection;
using ClickHouseSharp.Modeling;
using ClickHouseSharp.Migrations;
using ClickHouseSharp.Migrations.Diff;
using ClickHouseSharp.Migrations.Engine;
using ClickHouseSharp.Migrations.Runner;
using FluentAssertions;

namespace ClickHouseSharp.IntegrationTests;

[Collection("ClickHouse")]
public class MaterializedViewIntegrationTests
{
    private readonly ClickHouseFixture _fixture;

    public MaterializedViewIntegrationTests(ClickHouseFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task SchemaIntrospector_IntrospectsMaterializedViews()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_mv_introspect_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            // Create source table
            await ExecuteAsync(conn, $"""
                CREATE TABLE {dbName}.raw_events
                (
                    event_id UUID,
                    user_id UInt64,
                    event_name String,
                    created_at DateTime
                )
                ENGINE = MergeTree()
                ORDER BY (user_id, event_id)
                """);

            // Create MV with TO target table
            await ExecuteAsync(conn, $"""
                CREATE TABLE {dbName}.events_daily_target
                (
                    day Date,
                    user_id UInt64,
                    event_count UInt64
                )
                ENGINE = SummingMergeTree()
                ORDER BY (day, user_id)
                """);

            await ExecuteAsync(conn, $"""
                CREATE MATERIALIZED VIEW {dbName}.events_daily_to
                TO {dbName}.events_daily_target
                AS SELECT
                    toDate(created_at) AS day,
                    user_id,
                    count() AS event_count
                FROM {dbName}.raw_events
                GROUP BY day, user_id
                """);

            // Create MV with implicit storage (ENGINE)
            await ExecuteAsync(conn, $"""
                CREATE MATERIALIZED VIEW {dbName}.events_daily_engine
                ENGINE = SummingMergeTree()
                ORDER BY (day, user_id)
                AS SELECT
                    toDate(created_at) AS day,
                    user_id,
                    count() AS event_count
                FROM {dbName}.raw_events
                GROUP BY day, user_id
                """);

            var introspector = new SchemaIntrospector(conn);
            var schema = await introspector.IntrospectAsync(dbName);

            // MVs should be in MaterializedViews list
            schema.MaterializedViews.Should().HaveCount(2);

            var toMv = schema.MaterializedViews.First(mv => mv.Name == "events_daily_to");
            toMv.TargetTable.Should().NotBeNull();
            toMv.SelectQuery.Should().Contain("toDate(created_at)");

            var engineMv = schema.MaterializedViews.First(mv => mv.Name == "events_daily_engine");
            engineMv.TargetTable.Should().BeNull();
            engineMv.Engine.Should().NotBeNull();
            engineMv.Engine!.EngineName.Should().Be("SummingMergeTree");
            engineMv.SelectQuery.Should().Contain("toDate(created_at)");
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task SchemaIntrospector_MvNotInTablesList()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_mv_filter_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            await ExecuteAsync(conn, $"""
                CREATE TABLE {dbName}.source_table
                (
                    id UInt64,
                    value String,
                    ts DateTime
                )
                ENGINE = MergeTree()
                ORDER BY (id)
                """);

            await ExecuteAsync(conn, $"""
                CREATE MATERIALIZED VIEW {dbName}.my_mv
                ENGINE = MergeTree()
                ORDER BY (id)
                AS SELECT id, value FROM {dbName}.source_table
                """);

            var introspector = new SchemaIntrospector(conn);
            var schema = await introspector.IntrospectAsync(dbName);

            // Tables should only contain the source table, not the MV or .inner table
            schema.Tables.Should().HaveCount(1);
            schema.Tables[0].Name.Should().Be("source_table");

            // MV should be in its own list
            schema.MaterializedViews.Should().HaveCount(1);
            schema.MaterializedViews[0].Name.Should().Be("my_mv");
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    private class CreateSourceAndMvMigration : MigrationBase
    {
        public override string Id => "20260219001";
        public override string Name => "CreateSourceAndMv";

        public override void Up(MigrationBuilder builder)
        {
            builder.CreateTable("raw_events", table => table
                .Column("event_id", "UUID")
                .Column("user_id", "UInt64")
                .Column("event_name", "String")
                .Column("created_at", "DateTime")
                .MergeTree()
                .OrderBy("user_id", "event_id")
            );

            builder.CreateMaterializedView("events_summary",
                "SELECT toDate(created_at) AS day, user_id, count() AS cnt FROM raw_events GROUP BY day, user_id",
                mv => mv.Engine("SummingMergeTree").OrderBy("day", "user_id"));
        }

        public override void Down(MigrationBuilder builder)
        {
            builder.DropMaterializedView("events_summary");
            builder.DropTable("raw_events");
        }
    }

    private class DropMvMigration : MigrationBase
    {
        public override string Id => "20260219002";
        public override string Name => "DropMv";

        public override void Up(MigrationBuilder builder)
        {
            builder.DropMaterializedView("events_summary");
        }

        public override void Down(MigrationBuilder builder)
        {
            builder.CreateMaterializedView("events_summary",
                "SELECT toDate(created_at) AS day, user_id, count() AS cnt FROM raw_events GROUP BY day, user_id",
                mv => mv.Engine("SummingMergeTree").OrderBy("day", "user_id"));
        }
    }

    [Fact]
    public async Task MigrationEngine_CreateAndDropMaterializedView()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_mv_migrate_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            var engine = new MigrationEngine(new MigrationEngineOptions
            {
                ConnectionString = _fixture.ConnectionString,
                ConnectionFactory = _fixture.ConnectionFactory,
                Database = dbName,
                SafetyPolicy = new SafetyPolicy { AllowDropMaterializedView = true },
                LockOptions = new MigrationLockOptions
                {
                    PostInsertDelay = TimeSpan.FromMilliseconds(500),
                    HeartbeatInterval = TimeSpan.FromSeconds(5)
                }
            });

            // Create source table + MV
            var result = await engine.MigrateAsync([new CreateSourceAndMvMigration()]);
            result.Success.Should().BeTrue();

            // Verify MV exists
            var introspector = new SchemaIntrospector(conn);
            var schema = await introspector.IntrospectAsync(dbName);
            schema.MaterializedViews.Should().ContainSingle(mv => mv.Name == "events_summary");

            // Drop MV
            var result2 = await engine.MigrateAsync([new CreateSourceAndMvMigration(), new DropMvMigration()]);
            result2.Success.Should().BeTrue();

            // Verify MV is gone
            var schema2 = await introspector.IntrospectAsync(dbName);
            schema2.MaterializedViews.Should().BeEmpty();
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task MigrationEngine_Diff_DetectsMaterializedViewChanges()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_mv_diff_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            // Create source table and MV manually
            await ExecuteAsync(conn, $"""
                CREATE TABLE {dbName}.raw_events
                (
                    event_id UUID,
                    user_id UInt64,
                    event_name String,
                    created_at DateTime
                )
                ENGINE = MergeTree()
                ORDER BY (user_id, event_id)
                """);

            await ExecuteAsync(conn, $"""
                CREATE MATERIALIZED VIEW {dbName}.events_summary
                ENGINE = SummingMergeTree()
                ORDER BY (day, user_id)
                AS SELECT
                    toDate(created_at) AS day,
                    user_id,
                    count() AS cnt
                FROM {dbName}.raw_events
                GROUP BY day, user_id
                """);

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

            // Define desired schema with a DIFFERENT select query
            var desired = new SchemaBuilder()
                .Table<RawEvent>("raw_events")
                    .MergeTree()
                    .OrderBy(e => new { e.UserId, e.EventId })
                .MaterializedView("events_summary")
                    .SummingMergeTree()
                    .OrderBy("day", "user_id")
                    .SelectQuery("""
                        SELECT
                            toDate(created_at) AS day,
                            user_id,
                            count() AS cnt,
                            uniq(event_name) AS unique_events
                        FROM raw_events
                        GROUP BY day, user_id
                        """)
                .Build(dbName);

            var ops = await engine.DiffAsync(desired);

            // Should detect the MV change
            ops.Should().Contain(op => op is AlterMaterializedViewOp);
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

// ReSharper disable All
#pragma warning disable CS8618

class RawEvent
{
    public Guid EventId { get; set; }
    public ulong UserId { get; set; }
    public string EventName { get; set; }
    public DateTime CreatedAt { get; set; }
}

#pragma warning restore CS8618
// ReSharper restore All
