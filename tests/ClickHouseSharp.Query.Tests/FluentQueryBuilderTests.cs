using FluentAssertions;
using ClickHouseSharp.Query;
using Xunit;

namespace ClickHouseSharp.Query.Tests;

public sealed class FluentQueryBuilderTests
{
    [Fact]
    public void ToSql_SimpleSelect_AllColumns()
    {
        var sql = FluentQueryBuilder.From("events").ToSql();

        sql.Should().Contain("SELECT *");
        sql.Should().Contain("FROM events");
    }

    [Fact]
    public void ToSql_SelectColumns()
    {
        var sql = FluentQueryBuilder.From("events")
            .Select("user_id", "event_name")
            .ToSql();

        sql.Should().Contain("user_id, event_name");
    }

    [Fact]
    public void ToSql_Where()
    {
        var sql = FluentQueryBuilder.From("events")
            .Where("user_id = 1")
            .ToSql();

        sql.Should().Contain("WHERE user_id = 1");
    }

    [Fact]
    public void ToSql_MultipleWhere_CombinesWithAnd()
    {
        var sql = FluentQueryBuilder.From("events")
            .Where("a")
            .Where("b")
            .ToSql();

        sql.Should().Contain("WHERE (a AND b)");
    }

    [Fact]
    public void ToSql_Prewhere()
    {
        var sql = FluentQueryBuilder.From("events")
            .Prewhere("event_type = 'click'")
            .ToSql();

        sql.Should().Contain("PREWHERE");
    }

    [Fact]
    public void ToSql_Final()
    {
        var sql = FluentQueryBuilder.From("events")
            .Final()
            .ToSql();

        sql.Should().Contain("FROM events FINAL");
    }

    [Fact]
    public void ToSql_Sample()
    {
        var sql = FluentQueryBuilder.From("events")
            .Sample("0.1")
            .ToSql();

        sql.Should().Contain("FROM events SAMPLE 0.1");
    }

    [Fact]
    public void ToSql_SampleWithOffset()
    {
        var sql = FluentQueryBuilder.From("events")
            .Sample("0.1", "0.5")
            .ToSql();

        sql.Should().Contain("SAMPLE 0.1 OFFSET 0.5");
    }

    [Fact]
    public void ToSql_FinalAndSample()
    {
        var sql = FluentQueryBuilder.From("events")
            .Final()
            .Sample("0.1")
            .ToSql();

        sql.Should().Contain("FROM events FINAL SAMPLE 0.1");
    }

    [Fact]
    public void ToSql_GroupBy()
    {
        var sql = FluentQueryBuilder.From("events")
            .GroupBy("user_id")
            .ToSql();

        sql.Should().Contain("GROUP BY user_id");
    }

    [Fact]
    public void ToSql_GroupByWithTotals()
    {
        var sql = FluentQueryBuilder.From("events")
            .GroupBy("user_id")
            .WithTotals()
            .ToSql();

        sql.Should().Contain("GROUP BY user_id WITH TOTALS");
    }

    [Fact]
    public void ToSql_GroupByWithRollup()
    {
        var sql = FluentQueryBuilder.From("events")
            .GroupByWithRollup("user_id")
            .ToSql();

        sql.Should().Contain("GROUP BY user_id WITH ROLLUP");
    }

    [Fact]
    public void ToSql_OrderBy()
    {
        var sql = FluentQueryBuilder.From("events")
            .OrderBy("created_at")
            .ToSql();

        sql.Should().Contain("ORDER BY created_at ASC");
    }

    [Fact]
    public void ToSql_OrderByDesc()
    {
        var sql = FluentQueryBuilder.From("events")
            .OrderByDesc("created_at")
            .ToSql();

        sql.Should().Contain("ORDER BY created_at DESC");
    }

    [Fact]
    public void ToSql_Limit()
    {
        var sql = FluentQueryBuilder.From("events")
            .Limit(100)
            .ToSql();

        sql.Should().Contain("LIMIT 100");
    }

    [Fact]
    public void ToSql_LimitWithOffset()
    {
        var sql = FluentQueryBuilder.From("events")
            .Limit(100, 50)
            .ToSql();

        sql.Should().Contain("LIMIT 100 OFFSET 50");
    }

    [Fact]
    public void ToSql_LimitBy()
    {
        var sql = FluentQueryBuilder.From("events")
            .LimitBy(5, "user_id")
            .ToSql();

        sql.Should().Contain("LIMIT 5 BY user_id");
    }

    [Fact]
    public void ToSql_LeftJoin()
    {
        var sql = FluentQueryBuilder.From("events")
            .LeftJoin("users", "events.user_id = users.id")
            .ToSql();

        sql.Should().Contain("LEFT JOIN users ON");
    }

    [Fact]
    public void ToSql_GlobalLeftJoin()
    {
        var sql = FluentQueryBuilder.From("events")
            .GlobalLeftJoin("users", "events.user_id = users.id")
            .ToSql();

        sql.Should().Contain("GLOBAL LEFT JOIN");
    }

    [Fact]
    public void ToSql_AnyLeftJoin()
    {
        var sql = FluentQueryBuilder.From("events")
            .AnyLeftJoin("users", "events.user_id = users.id")
            .ToSql();

        sql.Should().Contain("ANY LEFT JOIN");
    }

    [Fact]
    public void ToSql_ArrayJoin()
    {
        var sql = FluentQueryBuilder.From("events")
            .ArrayJoin("tags")
            .ToSql();

        sql.Should().Contain("ARRAY JOIN tags");
    }

    [Fact]
    public void ToSql_LeftArrayJoin()
    {
        var sql = FluentQueryBuilder.From("events")
            .LeftArrayJoin("tags")
            .ToSql();

        sql.Should().Contain("LEFT ARRAY JOIN tags");
    }

    [Fact]
    public void ToSql_Setting()
    {
        var sql = FluentQueryBuilder.From("events")
            .Setting("max_threads", "4")
            .ToSql();

        sql.Should().Contain("SETTINGS max_threads = 4");
    }

    [Fact]
    public void ToSql_Subquery()
    {
        var inner = FluentQueryBuilder.From("events").Select("user_id");
        var sql = FluentQueryBuilder.FromSubquery(inner, "sub").ToSql();

        sql.Should().Contain("FROM (SELECT");
        sql.Should().Contain(") AS sub");
    }

    [Fact]
    public void ToSql_TableFunction()
    {
        var sql = FluentQueryBuilder.FromTableFunction("remote", "'host'", "'db'", "'tbl'").ToSql();

        sql.Should().Contain("FROM remote('host', 'db', 'tbl')");
    }

    [Fact]
    public void ToSql_Cte()
    {
        var inner = FluentQueryBuilder.From("events").Select("user_id");
        var sql = FluentQueryBuilder.With("cte", inner)
            .SetFrom("cte")
            .Select("*")
            .ToSql();

        sql.Should().Contain("WITH cte AS (");
        sql.Should().Contain("SELECT");
    }

    [Fact]
    public void ToSql_OrderByWithFill()
    {
        var sql = FluentQueryBuilder.From("events")
            .OrderByWithFill("dt", "'2024-01-01'", "'2024-12-31'", "1")
            .ToSql();

        sql.Should().Contain("WITH FILL FROM");
    }

    [Fact]
    public void ToSql_AllClauses_CorrectOrder()
    {
        var sql = FluentQueryBuilder.From("events")
            .Select("user_id", "count(*) as cnt")
            .Prewhere("event_type = 'click'")
            .Where("user_id > 0")
            .GroupBy("user_id")
            .OrderBy("cnt")
            .Limit(10)
            .ToSql();

        var prewhereIndex = sql.IndexOf("PREWHERE", StringComparison.Ordinal);
        var whereIndex = sql.IndexOf("WHERE", StringComparison.Ordinal);
        var groupByIndex = sql.IndexOf("GROUP BY", StringComparison.Ordinal);
        var orderByIndex = sql.IndexOf("ORDER BY", StringComparison.Ordinal);

        prewhereIndex.Should().BeLessThan(whereIndex);
        whereIndex.Should().BeLessThan(groupByIndex);
        groupByIndex.Should().BeLessThan(orderByIndex);
    }
}
