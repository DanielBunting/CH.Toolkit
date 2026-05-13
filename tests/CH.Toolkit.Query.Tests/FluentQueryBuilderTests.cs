using FluentAssertions;
using CH.Toolkit.Query;
using Xunit;

namespace CH.Toolkit.Query.Tests;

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

    // --- Edge cases not previously covered ---

    [Fact]
    public void ToSql_LimitBy_MultipleExpressions()
    {
        var sql = FluentQueryBuilder.From("events")
            .OrderBy("created_at", descending: true)
            .LimitBy(3, "user_id", "event_type")
            .ToSql();

        sql.Should().Contain("LIMIT 3 BY");
        sql.Should().Contain("user_id");
        sql.Should().Contain("event_type");
    }

    [Fact]
    public void ToSql_SetOps_AllSixOperatorsRender()
    {
        // Cover the two combinator forms not exercised elsewhere (IntersectDistinct, ExceptAll)
        // and re-confirm the other four — six total Set ops in FluentQueryBuilder.
        var a = FluentQueryBuilder.From("a");
        var b = FluentQueryBuilder.From("b");
        a.UnionAll(b).ToSql().Should().Contain("UNION ALL");

        FluentQueryBuilder.From("a").UnionDistinct(FluentQueryBuilder.From("b"))
            .ToSql().Should().Contain("UNION DISTINCT");
        FluentQueryBuilder.From("a").IntersectAll(FluentQueryBuilder.From("b"))
            .ToSql().Should().Contain("INTERSECT");
        FluentQueryBuilder.From("a").IntersectDistinct(FluentQueryBuilder.From("b"))
            .ToSql().Should().Contain("INTERSECT DISTINCT");
        FluentQueryBuilder.From("a").ExceptAll(FluentQueryBuilder.From("b"))
            .ToSql().Should().Contain("EXCEPT ALL");
        FluentQueryBuilder.From("a").ExceptDistinct(FluentQueryBuilder.From("b"))
            .ToSql().Should().Contain("EXCEPT");
    }

    [Fact]
    public void ToSql_SetOps_MixedChain_PreservesOrder()
    {
        var sql = FluentQueryBuilder.From("a")
            .UnionAll(FluentQueryBuilder.From("b"))
            .IntersectAll(FluentQueryBuilder.From("c"))
            .ExceptDistinct(FluentQueryBuilder.From("d"))
            .ToSql();

        var unionPos = sql.IndexOf("UNION ALL", StringComparison.Ordinal);
        var intersectPos = sql.IndexOf("INTERSECT", StringComparison.Ordinal);
        var exceptPos = sql.IndexOf("EXCEPT", StringComparison.Ordinal);
        unionPos.Should().BeGreaterThan(0);
        intersectPos.Should().BeGreaterThan(unionPos);
        exceptPos.Should().BeGreaterThan(intersectPos);
    }

    [Fact]
    public void ToSql_GroupByWithRollup_RendersWithRollup()
    {
        var sql = FluentQueryBuilder.From("events")
            .Select("user_id", "event_type", "count() AS cnt")
            .GroupByWithRollup("user_id", "event_type")
            .ToSql();

        sql.Should().Contain("GROUP BY");
        sql.Should().Contain("WITH ROLLUP");
    }

    [Fact]
    public void ToSql_GroupByWithCube_RendersWithCube()
    {
        var sql = FluentQueryBuilder.From("events")
            .Select("user_id", "event_type", "count() AS cnt")
            .GroupByWithCube("user_id", "event_type")
            .ToSql();

        sql.Should().Contain("WITH CUBE");
    }

    [Fact]
    public void ToSql_GroupBy_WithTotals_AppendsWithTotals()
    {
        var sql = FluentQueryBuilder.From("events")
            .Select("user_id", "count() AS cnt")
            .GroupBy("user_id")
            .WithTotals()
            .ToSql();

        sql.Should().Contain("WITH TOTALS");
    }

    [Fact]
    public void ToSql_Having_RendersAfterGroupBy()
    {
        var sql = FluentQueryBuilder.From("events")
            .Select("user_id", "count() AS cnt")
            .GroupBy("user_id")
            .Having("count() > 10")
            .ToSql();

        var groupByPos = sql.IndexOf("GROUP BY", StringComparison.Ordinal);
        var havingPos = sql.IndexOf("HAVING", StringComparison.Ordinal);
        havingPos.Should().BeGreaterThan(groupByPos);
        sql.Should().Contain("count() > 10");
    }

    [Fact]
    public void ToSql_AsofLeftJoin_RendersAsofKeyword()
    {
        var sql = FluentQueryBuilder.From("quotes")
            .AsofLeftJoin("trades", "quotes.symbol = trades.symbol AND quotes.ts >= trades.ts")
            .ToSql();

        sql.Should().Contain("ASOF");
        sql.Should().Contain("LEFT JOIN");
    }

    [Fact]
    public void ToSql_AnyLeftJoin_RendersAnyKeyword()
    {
        var sql = FluentQueryBuilder.From("a")
            .AnyLeftJoin("b", "a.id = b.id")
            .ToSql();

        sql.Should().Contain("ANY");
        sql.Should().Contain("LEFT JOIN");
    }

    [Fact]
    public void ToSql_ArrayJoin_RendersArrayJoin()
    {
        var sql = FluentQueryBuilder.From("events")
            .Select("user_id", "tag")
            .ArrayJoin("tags AS tag")
            .ToSql();

        sql.Should().Contain("ARRAY JOIN");
        sql.Should().Contain("tags AS tag");
    }

    [Fact]
    public void ToSql_LeftArrayJoin_RendersLeftArrayJoin()
    {
        var sql = FluentQueryBuilder.From("events")
            .Select("user_id", "tag")
            .LeftArrayJoin("tags AS tag")
            .ToSql();

        sql.Should().Contain("LEFT ARRAY JOIN");
    }

    [Fact]
    public void ToSql_Cte_ReferencedInOuterFrom()
    {
        // Build a CTE then reference its name in the outer query.
        var inner = FluentQueryBuilder.From("events").Select("user_id").Where("event_type = 'click'");
        var sql = FluentQueryBuilder.With("clicks", inner)
            .SetFrom("clicks")
            .Select("user_id")
            .ToSql();

        sql.Should().Contain("WITH clicks AS");
        sql.Should().Contain("FROM clicks");
    }

    [Fact]
    public void ToSql_NestedSubqueries_AllAliasesPreserved()
    {
        var innermost = FluentQueryBuilder.From("events").Select("user_id");
        var middle = FluentQueryBuilder.FromSubquery(innermost, "inner_q")
            .Select("user_id");
        var sql = FluentQueryBuilder.FromSubquery(middle, "mid_q")
            .Select("user_id")
            .ToSql();

        sql.Should().Contain("AS inner_q");
        sql.Should().Contain("AS mid_q");
    }

    [Fact]
    public void ToSql_DistinctOn_MultipleColumns()
    {
        var sql = FluentQueryBuilder.From("events")
            .DistinctOn("user_id", "event_type")
            .ToSql();

        sql.Should().Contain("DISTINCT ON");
        sql.Should().Contain("user_id");
        sql.Should().Contain("event_type");
    }
}
