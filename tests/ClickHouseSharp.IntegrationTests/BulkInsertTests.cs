using ClickHouseSharp.Data;
using ClickHouseSharp.Query;
using FluentAssertions;
using Xunit;

namespace ClickHouseSharp.IntegrationTests;

[Collection("ClickHouse")]
public class BulkInsertTests
{
    private readonly ClickHouseFixture _fixture;

    public BulkInsertTests(ClickHouseFixture fixture) => _fixture = fixture;

    private ClickHouseContext CreateContext(string database = "default")
    {
        return new ClickHouseContext(new ClickHouseContextOptions
        {
            ConnectionString = _fixture.ConnectionString,
            Database = database,
            NamingConvention = ColumnNamingConvention.SnakeCase
        });
    }

    [Fact]
    public async Task BulkInsert_inserts_rows_and_reads_back()
    {
        await using var ctx = CreateContext();

        await ctx.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS default.bulk_test_basic (
                id Int64,
                name String,
                value Float64
            ) ENGINE = MergeTree() ORDER BY id
            """);

        var rows = Enumerable.Range(1, 10).Select(i => new BasicRow
        {
            Id = i,
            Name = $"item_{i}",
            Value = i * 1.5
        }).ToList();

        await ctx.BulkInsertAsync("bulk_test_basic", rows);

        var result = await ctx.QueryAsync<BasicRow>("SELECT id, name, value FROM default.bulk_test_basic ORDER BY id");
        result.Should().HaveCount(10);
        result[0].Id.Should().Be(1);
        result[0].Name.Should().Be("item_1");
        result[0].Value.Should().Be(1.5);
        result[9].Id.Should().Be(10);
    }

    [Fact]
    public async Task BulkInsert_handles_various_types()
    {
        await using var ctx = CreateContext();

        await ctx.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS default.bulk_test_types (
                id Int64,
                name String,
                is_active UInt8,
                created_at DateTime,
                amount Float64
            ) ENGINE = MergeTree() ORDER BY id
            """);

        var now = new DateTime(2024, 6, 15, 12, 0, 0, DateTimeKind.Utc);
        var rows = new[]
        {
            new TypedRow { Id = 1, Name = "first", IsActive = true, CreatedAt = now, Amount = 99.99 },
            new TypedRow { Id = 2, Name = "second", IsActive = false, CreatedAt = now.AddHours(1), Amount = 0 },
        };

        await ctx.BulkInsertAsync("bulk_test_types", rows);

        var result = await ctx.QueryAsync<TypedRow>("SELECT id, name, is_active, created_at, amount FROM default.bulk_test_types ORDER BY id");
        result.Should().HaveCount(2);
        result[0].Name.Should().Be("first");
        result[0].IsActive.Should().BeTrue();
        result[0].Amount.Should().Be(99.99);
        result[1].IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task BulkInsert_empty_collection_is_noop()
    {
        await using var ctx = CreateContext();

        await ctx.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS default.bulk_test_empty (
                id Int64
            ) ENGINE = MergeTree() ORDER BY id
            """);

        // Should not throw
        await ctx.BulkInsertAsync("bulk_test_empty", Array.Empty<BasicRow>());

        var result = await ctx.QueryAsync<CountResult>("SELECT count() AS cnt FROM default.bulk_test_empty");
        result[0].Cnt.Should().Be(0);
    }

    [Fact]
    public async Task BulkInsert_via_set()
    {
        await using var ctx = CreateContext();

        await ctx.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS default.basic_row (
                id Int64,
                name String,
                value Float64
            ) ENGINE = MergeTree() ORDER BY id
            """);

        var set = ctx.Set<BasicRow>();
        await set.InsertAsync(new BasicRow { Id = 42, Name = "via_set", Value = 3.14 });

        var result = await ctx.QueryAsync<BasicRow>("SELECT id, name, value FROM default.basic_row");
        result.Should().ContainSingle();
        result[0].Id.Should().Be(42);
        result[0].Name.Should().Be("via_set");
    }

    [Fact]
    public async Task BulkInsert_large_batch()
    {
        await using var ctx = CreateContext();

        await ctx.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS default.bulk_test_large (
                id Int64,
                name String,
                value Float64
            ) ENGINE = MergeTree() ORDER BY id
            """);

        var rows = Enumerable.Range(1, 5000).Select(i => new BasicRow
        {
            Id = i,
            Name = $"row_{i}",
            Value = i * 0.1
        });

        await ctx.BulkInsertAsync("bulk_test_large", rows);

        var result = await ctx.QueryAsync<CountResult>("SELECT count() AS cnt FROM default.bulk_test_large");
        result[0].Cnt.Should().Be(5000);
    }
}

public class BasicRow
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public double Value { get; set; }
}

public class TypedRow
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public double Amount { get; set; }
}

public class CountResult
{
    public long Cnt { get; set; }
}
