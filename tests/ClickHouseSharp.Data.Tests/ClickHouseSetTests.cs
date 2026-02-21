using FluentAssertions;
using Xunit;
using ClickHouseSharp.Data;
using ClickHouseSharp.Query;

namespace ClickHouseSharp.Data.Tests;

public class ClickHouseSetTests
{
    [Fact]
    public void AsQueryable_produces_correct_sql_with_snake_case()
    {
        var ctx = CreateContext();
        var set = ctx.Set<TestEvent>();

        var sql = set.AsQueryable().ToSql();

        sql.Should().Contain("test_db.test_event");
    }

    [Fact]
    public void AsQueryable_with_where_produces_filtered_sql()
    {
        var ctx = CreateContext();
        var set = ctx.Set<TestEvent>();

        var sql = set.AsQueryable()
            .Where(e => e.EventType == "click")
            .ToSql();

        sql.Should().Contain("test_db.test_event");
        sql.Should().Contain("event_type");
        sql.Should().Contain("click");
    }

    [Fact]
    public void AsQueryable_with_take_produces_limited_sql()
    {
        var ctx = CreateContext();
        var set = ctx.Set<TestEvent>();

        var sql = set.AsQueryable()
            .Take(100)
            .ToSql();

        sql.Should().Contain("LIMIT 100");
    }

    [Fact]
    public void AsQueryable_with_custom_table_name()
    {
        var ctx = CreateContext();
        var set = ctx.Set<TestEvent>("events_v2");

        var sql = set.AsQueryable().ToSql();

        sql.Should().Contain("test_db.events_v2");
    }

    [Fact]
    public void AsQueryable_with_table_attribute()
    {
        var ctx = CreateContext();
        var set = ctx.Set<CustomNamedEntity>();

        var sql = set.AsQueryable().ToSql();

        sql.Should().Contain("test_db.my_custom_table");
    }

    private static ClickHouseContext CreateContext()
    {
        return new ClickHouseContext(new ClickHouseContextOptions
        {
            ConnectionString = "Host=localhost",
            Database = "test_db"
        });
    }
}

[Table("my_custom_table")]
public class CustomNamedEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}
