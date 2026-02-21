using ClickHouseSharp.Introspection;
using ClickHouseSharp.Types;
using FluentAssertions;

namespace ClickHouseSharp.IntegrationTests;

[Collection("ClickHouse")]
public class SchemaIntrospectorTests
{
    private readonly ClickHouseFixture _fixture;

    public SchemaIntrospectorTests(ClickHouseFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Introspect_BasicTable()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_introspect_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            await ExecuteAsync(conn, $"""
                CREATE TABLE {dbName}.events
                (
                    id UInt64,
                    name String,
                    created_at DateTime
                )
                ENGINE = MergeTree()
                ORDER BY (id)
                """);

            var introspector = new SchemaIntrospector(conn);
            var schema = await introspector.IntrospectAsync(dbName);

            schema.Name.Should().Be(dbName);
            schema.Tables.Should().HaveCount(1);

            var table = schema.Tables[0];
            table.Name.Should().Be("events");
            table.Columns.Should().HaveCount(3);
            table.Columns[0].Name.Should().Be("id");
            table.Columns[0].Type.Should().Be(new ChUInt64());
            table.Columns[1].Name.Should().Be("name");
            table.Columns[1].Type.Should().Be(new ChString());
            table.Columns[2].Name.Should().Be("created_at");
            table.Columns[2].Type.Should().Be(new ChDateTime());
            table.Engine.EngineName.Should().Be("MergeTree");
            table.Engine.OrderBy.Should().BeEquivalentTo(["id"]);
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task Introspect_ComplexTable()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_complex_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            await ExecuteAsync(conn, $"""
                CREATE TABLE {dbName}.user_events
                (
                    event_id UUID,
                    user_id UInt64,
                    event_type LowCardinality(String),
                    payload String,
                    created_at DateTime64(3),
                    INDEX idx_event_type event_type TYPE set(100) GRANULARITY 4
                )
                ENGINE = ReplacingMergeTree(created_at)
                ORDER BY (user_id, event_id)
                PARTITION BY toYYYYMM(created_at)
                SETTINGS index_granularity = 8192
                """);

            var introspector = new SchemaIntrospector(conn);
            var schema = await introspector.IntrospectAsync(dbName);

            var table = schema.Tables[0];
            table.Engine.EngineName.Should().Be("ReplacingMergeTree");
            table.Engine.OrderBy.Should().BeEquivalentTo(["user_id", "event_id"]);
            table.Engine.PartitionBy.Should().BeEquivalentTo(["toYYYYMM(created_at)"]);

            var eventTypeCol = table.Columns.First(c => c.Name == "event_type");
            eventTypeCol.Type.Should().Be(new ChLowCardinality(new ChString()));

            table.Indexes.Should().HaveCount(1);
            table.Indexes[0].Name.Should().Be("idx_event_type");

            table.Engine.Settings.Should().ContainKey("index_granularity");
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task Introspect_SpecificTables()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_specific_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            await ExecuteAsync(conn, $"CREATE TABLE {dbName}.t1 (id UInt64) ENGINE = MergeTree() ORDER BY (id)");
            await ExecuteAsync(conn, $"CREATE TABLE {dbName}.t2 (id UInt64) ENGINE = MergeTree() ORDER BY (id)");
            await ExecuteAsync(conn, $"CREATE TABLE {dbName}.t3 (id UInt64) ENGINE = MergeTree() ORDER BY (id)");

            var introspector = new SchemaIntrospector(conn);
            var schema = await introspector.IntrospectAsync(dbName, ["t1", "t3"]);

            schema.Tables.Should().HaveCount(2);
            schema.Tables.Select(t => t.Name).Should().BeEquivalentTo(["t1", "t3"]);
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
