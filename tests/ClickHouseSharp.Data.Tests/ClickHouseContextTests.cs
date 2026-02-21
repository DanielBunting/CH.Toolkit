using FluentAssertions;
using Xunit;
using ClickHouseSharp.Data;
using ClickHouseSharp.Query;

namespace ClickHouseSharp.Data.Tests;

public class ClickHouseContextTests
{
    [Fact]
    public void Set_uses_naming_convention_for_table_name()
    {
        var options = new ClickHouseContextOptions
        {
            ConnectionString = "Host=localhost",
            Database = "test_db"
        };

        var ctx = new ClickHouseContext(options);
        var set = ctx.Set<TestEvent>();

        // Should produce SQL using snake_case table name
        var sql = set.AsQueryable().ToSql();
        sql.Should().Contain("test_db");
        sql.Should().Contain("test_event");
    }

    [Fact]
    public void Set_with_explicit_table_name()
    {
        var options = new ClickHouseContextOptions
        {
            ConnectionString = "Host=localhost",
            Database = "analytics"
        };

        var ctx = new ClickHouseContext(options);
        var set = ctx.Set<TestEvent>("custom_events");

        var sql = set.AsQueryable().ToSql();
        sql.Should().Contain("analytics");
        sql.Should().Contain("custom_events");
    }

    [Fact]
    public async Task DisposeAsync_can_be_called_multiple_times()
    {
        var options = new ClickHouseContextOptions
        {
            ConnectionString = "Host=localhost",
            Database = "test_db"
        };

        var ctx = new ClickHouseContext(options);
        // No connection opened, should not throw
        await ctx.DisposeAsync();
        await ctx.DisposeAsync();
    }

    [Fact]
    public void Options_are_exposed()
    {
        var options = new ClickHouseContextOptions
        {
            ConnectionString = "Host=localhost",
            Database = "my_db"
        };

        var ctx = new ClickHouseContext(options);
        ctx.Options.Database.Should().Be("my_db");
        ctx.Options.ConnectionString.Should().Be("Host=localhost");
    }
}

public class TestEvent
{
    public string EventType { get; set; } = "";
    public DateTime Timestamp { get; set; }
    public int UserId { get; set; }
}
