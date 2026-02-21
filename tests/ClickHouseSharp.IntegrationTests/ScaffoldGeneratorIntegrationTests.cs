using ClickHouseSharp.Introspection;
using ClickHouseSharp.Schema.CodeGen;
using FluentAssertions;

namespace ClickHouseSharp.IntegrationTests;

[Collection("ClickHouse")]
public class ScaffoldGeneratorIntegrationTests
{
    private readonly ClickHouseFixture _fixture;

    public ScaffoldGeneratorIntegrationTests(ClickHouseFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task RoundTrip_IntrospectAndGenerate()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_scaffold_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            await ExecuteAsync(conn, $"""
                CREATE TABLE {dbName}.user_events
                (
                    event_id UUID,
                    user_id UInt64,
                    event_name LowCardinality(String),
                    created_at DateTime64(3)
                )
                ENGINE = MergeTree()
                ORDER BY (user_id, event_id)
                """);

            // Introspect
            var introspector = new SchemaIntrospector(conn);
            var schema = await introspector.IntrospectAsync(dbName);

            // Scaffold
            var generator = new ScaffoldGenerator();
            var result = generator.Generate(schema, new ScaffoldOptions(
                Namespace: "TestApp.Models",
                GenerateSchemaBuilder: true
            ));

            // Should produce POCO + builder config
            result.Files.Should().HaveCount(2);

            var pocoFile = result.Files.First(f => f.FileName == "UserEvents.cs");
            pocoFile.Content.Should().Contain("namespace TestApp.Models;");
            pocoFile.Content.Should().Contain("public class UserEvents");
            pocoFile.Content.Should().Contain("Guid EventId");
            pocoFile.Content.Should().Contain("ulong UserId");
            pocoFile.Content.Should().Contain("string EventName");
            pocoFile.Content.Should().Contain("DateTimeOffset CreatedAt");

            var builderFile = result.Files.First(f => f.FileName == "SchemaBuilderConfiguration.cs");
            builderFile.Content.Should().Contain("builder.Table<UserEvents>(\"user_events\")");
            builderFile.Content.Should().Contain(".MergeTree()");
            builderFile.Content.Should().Contain(".OrderBy(");
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task RoundTrip_MultipleTables()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_scaffold_m_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            await ExecuteAsync(conn, $"CREATE TABLE {dbName}.users (id UInt64, name String) ENGINE = MergeTree() ORDER BY (id)");
            await ExecuteAsync(conn, $"CREATE TABLE {dbName}.orders (id UInt64, user_id UInt64, total Float64) ENGINE = MergeTree() ORDER BY (id)");

            var introspector = new SchemaIntrospector(conn);
            var schema = await introspector.IntrospectAsync(dbName);

            var generator = new ScaffoldGenerator();
            var result = generator.Generate(schema);

            result.Files.Should().HaveCount(2);
            result.Files.Select(f => f.FileName).Should().BeEquivalentTo(["Users.cs", "Orders.cs"]);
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
