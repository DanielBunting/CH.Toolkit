using FluentAssertions;
using ClickHouseSharp.Query;
using Xunit;
using ChQuery = ClickHouseSharp.Query.Query;

namespace ClickHouseSharp.Query.Tests;

public sealed class LinqQueryTests
{
    public class Event
    {
        public int EventId { get; set; }
        public string EventName { get; set; } = "";
        public string EventType { get; set; } = "";
        public int UserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public double Amount { get; set; }
    }

    [Table("custom_users")]
    public class User
    {
        public int Id { get; set; }
        [Column("full_name")]
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
    }

    [Fact]
    public void ToSql_SimpleSelect_AllColumns()
    {
        var sql = ChQuery.From<Event>().ToSql();

        sql.Should().Contain("SELECT *");
        sql.Should().Contain("FROM event");
    }

    [Fact]
    public void ToSql_Where_SimpleCondition()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => e.UserId == 5)
            .ToSql();

        sql.Should().Contain("WHERE (user_id = 5)");
    }

    [Fact]
    public void ToSql_Where_MultipleConditions()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => e.UserId == 5 && e.EventType == "click")
            .ToSql();

        sql.Should().Contain("AND");
    }

    [Fact]
    public void ToSql_Where_OrCondition()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => e.UserId == 5 || e.UserId == 10)
            .ToSql();

        sql.Should().Contain("OR");
    }

    [Fact]
    public void ToSql_Where_CapturedVariable()
    {
        var id = 42;
        var sql = ChQuery.From<Event>()
            .Where(e => e.UserId == id)
            .ToSql();

        sql.Should().Contain("(user_id = 42)");
    }

    [Fact]
    public void ToSql_Select_AnonymousType()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { e.UserId, e.EventName })
            .ToSql();

        sql.Should().Contain("SELECT user_id, event_name");
    }

    [Fact]
    public void ToSql_Select_WithAlias()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { Id = e.UserId })
            .ToSql();

        sql.Should().Contain("SELECT user_id AS id");
    }

    [Fact]
    public void ToSql_OrderBy()
    {
        var sql = ChQuery.From<Event>()
            .OrderBy(e => e.CreatedAt)
            .ToSql();

        sql.Should().Contain("ORDER BY created_at ASC");
    }

    [Fact]
    public void ToSql_OrderByDescending()
    {
        var sql = ChQuery.From<Event>()
            .OrderByDescending(e => e.CreatedAt)
            .ToSql();

        sql.Should().Contain("ORDER BY created_at DESC");
    }

    [Fact]
    public void ToSql_ThenBy()
    {
        var sql = ChQuery.From<Event>()
            .OrderBy(e => e.UserId)
            .ThenByDescending(e => e.CreatedAt)
            .ToSql();

        sql.Should().Contain("ORDER BY");
        var orderByIndex = sql.IndexOf("ORDER BY", StringComparison.Ordinal);
        var afterOrderBy = sql.Substring(orderByIndex);
        afterOrderBy.Should().Contain("user_id");
        afterOrderBy.Should().Contain("created_at");
    }

    [Fact]
    public void ToSql_Take()
    {
        var sql = ChQuery.From<Event>()
            .Take(100)
            .ToSql();

        sql.Should().Contain("LIMIT 100");
    }

    [Fact]
    public void ToSql_Skip_And_Take()
    {
        var sql = ChQuery.From<Event>()
            .Skip(50)
            .Take(100)
            .ToSql();

        sql.Should().Contain("LIMIT 100 OFFSET 50");
    }

    [Fact]
    public void ToSql_Distinct()
    {
        var sql = ChQuery.From<Event>()
            .Distinct()
            .ToSql();

        sql.Should().Contain("SELECT DISTINCT");
    }

    [Fact]
    public void ToSql_StringContains()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => e.EventName.Contains("click"))
            .ToSql();

        sql.Should().Contain("LIKE '%click%'");
    }

    [Fact]
    public void ToSql_StringStartsWith()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => e.EventName.StartsWith("ev"))
            .ToSql();

        sql.Should().Contain("LIKE 'ev%'");
    }

    [Fact]
    public void ToSql_StringEndsWith()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => e.EventName.EndsWith("ed"))
            .ToSql();

        sql.Should().Contain("LIKE '%ed'");
    }

    [Fact]
    public void ToSql_DateTimeYear()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => e.CreatedAt.Year == 2024)
            .ToSql();

        sql.Should().Contain("toYear(created_at)");
    }

    [Fact]
    public void ToSql_SnakeCase()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { e.CreatedAt })
            .ToSql();

        sql.Should().Contain("created_at");
    }

    [Fact]
    public void ToSql_TableAttribute()
    {
        var sql = ChQuery.From<User>().ToSql();

        sql.Should().Contain("FROM custom_users");
    }

    [Fact]
    public void ToSql_ColumnAttribute()
    {
        var sql = ChQuery.From<User>()
            .Select(u => new { u.Name })
            .ToSql();

        sql.Should().Contain("full_name");
    }

    [Fact]
    public void ToSql_ContainsList()
    {
        var ids = new[] { 1, 2, 3 };
        var sql = ChQuery.From<Event>()
            .Where(e => ids.Contains(e.UserId))
            .ToSql();

        sql.Should().Contain("user_id IN (1, 2, 3)");
    }

    [Fact]
    public void ToSql_FromWithTableName()
    {
        var sql = ChQuery.From<Event>("my_events").ToSql();

        sql.Should().Contain("FROM my_events");
    }

    [Fact]
    public void ToSql_FromWithDatabaseAndTable()
    {
        var sql = ChQuery.From<Event>("mydb", "my_events").ToSql();

        sql.Should().Contain("FROM mydb.my_events");
    }
}
