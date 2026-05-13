using CH.Toolkit.Introspection;
using CH.Toolkit.Types;
using CH.Toolkit.Types.Tests;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// Round-trip test for every <see cref="ClickHouseType"/> variant against a real ClickHouse:
/// emit <c>CREATE TABLE</c> with the type, introspect, and assert the introspected
/// <see cref="ColumnSchema"/> reports the same type.
/// The catalog of types lives in <see cref="AllClickHouseTypes"/>; a completeness test in
/// the Types.Tests project ensures every variant is registered.
/// </summary>
[Collection("ClickHouse")]
public class AllTypesSchemaRoundTripTests
{
    private readonly ClickHouseFixture _fixture;

    public AllTypesSchemaRoundTripTests(ClickHouseFixture fixture) => _fixture = fixture;

    [Theory]
    [MemberData(nameof(AllClickHouseTypes.IntegrationSafe), MemberType = typeof(AllClickHouseTypes))]
    public async Task Type_round_trips_through_clickhouse(ClickHouseType type)
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "rt");
        try
        {
            var createTable = $"""
                CREATE TABLE {db}.t
                (
                    id UInt64,
                    col {type.ToSql()}
                )
                ENGINE = MergeTree()
                ORDER BY id
                """;
            await TestHelpers.ExecuteAsync(conn, createTable);

            var schema = await new SchemaIntrospector(conn).IntrospectAsync(db);
            var col = schema.Tables.Single().Columns.Single(c => c.Name == "col");

            col.Type.Should().Be(type,
                "ClickHouse should report the same type that was used in CREATE TABLE " +
                $"(rendered as '{type.ToSql()}')");
        }
        finally
        {
            await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}");
        }
    }
}
