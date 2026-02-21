using FluentAssertions;
using ClickHouseSharp.Query;
using ClickHouseSharp.Sql;
using Xunit;
using ChQuery = ClickHouseSharp.Query.Query;

namespace ClickHouseSharp.Query.Tests;

public sealed class CombinatorAndParamTests
{
    public class Event
    {
        public int EventId { get; set; }
        public string EventName { get; set; } = "";
        public int UserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public double Amount { get; set; }
        public bool IsActive { get; set; }
    }

    // ── Aggregate combinator tests ──

    [Fact]
    public void AvgIf_TranslatesToAvgIf()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { Avg = Ch.AvgIf(e.Amount, e.IsActive) })
            .ToSql();

        sql.Should().Contain("avgIf(amount, is_active)");
    }

    [Fact]
    public void MinIf_TranslatesToMinIf()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { M = Ch.MinIf(e.Amount, e.UserId > 0) })
            .ToSql();

        sql.Should().Contain("minIf(amount,");
    }

    [Fact]
    public void MaxIf_TranslatesToMaxIf()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { M = Ch.MaxIf(e.Amount, e.IsActive) })
            .ToSql();

        sql.Should().Contain("maxIf(amount, is_active)");
    }

    [Fact]
    public void UniqIf_TranslatesToUniqIf()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { U = Ch.UniqIf(e.UserId, e.IsActive) })
            .ToSql();

        sql.Should().Contain("uniqIf(user_id, is_active)");
    }

    [Fact]
    public void UniqExactIf_TranslatesToUniqExactIf()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { U = Ch.UniqExactIf(e.UserId, e.IsActive) })
            .ToSql();

        sql.Should().Contain("uniqExactIf(user_id, is_active)");
    }

    [Fact]
    public void SumOrDefault_TranslatesToSumOrDefault()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { S = Ch.SumOrDefault(e.Amount) })
            .ToSql();

        sql.Should().Contain("sumOrDefault(amount)");
    }

    [Fact]
    public void AvgOrDefault_TranslatesToAvgOrDefault()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { A = Ch.AvgOrDefault(e.Amount) })
            .ToSql();

        sql.Should().Contain("avgOrDefault(amount)");
    }

    [Fact]
    public void UniqState_TranslatesToUniqState()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { S = Ch.UniqState(e.UserId) })
            .ToSql();

        sql.Should().Contain("uniqState(user_id)");
    }

    [Fact]
    public void SumState_TranslatesToSumState()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { S = Ch.SumState(e.Amount) })
            .ToSql();

        sql.Should().Contain("sumState(amount)");
    }

    [Fact]
    public void CountState_TranslatesToCountState()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { C = Ch.CountState() })
            .ToSql();

        sql.Should().Contain("countState()");
    }

    [Fact]
    public void UniqMerge_TranslatesToUniqMerge()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { U = Ch.UniqMerge(e.UserId) })
            .ToSql();

        sql.Should().Contain("uniqMerge(user_id)");
    }

    [Fact]
    public void SumMerge_TranslatesToSumMerge()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { S = Ch.SumMerge(e.Amount) })
            .ToSql();

        sql.Should().Contain("sumMerge(amount)");
    }

    [Fact]
    public void CountMerge_TranslatesToCountMerge()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { C = Ch.CountMerge(e.UserId) })
            .ToSql();

        sql.Should().Contain("countMerge(user_id)");
    }

    // ── Parameterized query tests ──

    [Fact]
    public void Param_Int64_InWhere()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => e.EventId == Ch.Param<int>("id"))
            .ToSql();

        sql.Should().Contain("{id:Int32}");
    }

    [Fact]
    public void Param_String_InWhere()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => e.EventName == Ch.Param<string>("name"))
            .ToSql();

        sql.Should().Contain("{name:String}");
    }

    [Fact]
    public void Param_Long_InWhere()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => e.UserId == Ch.Param<long>("userId"))
            .ToSql();

        sql.Should().Contain("{userId:Int64}");
    }

    [Fact]
    public void Param_Double_InSelect()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { Threshold = Ch.Param<double>("threshold") })
            .ToSql();

        sql.Should().Contain("{threshold:Float64}");
    }

    // ── Fluent set operation tests ──

    [Fact]
    public void Fluent_UnionAll()
    {
        var q1 = FluentQueryBuilder.From("table_a").Select("id", "name");
        var q2 = FluentQueryBuilder.From("table_b").Select("id", "name");

        var sql = q1.UnionAll(q2).ToSql();

        sql.Should().Contain("FROM table_a");
        sql.Should().Contain("UNION ALL");
        sql.Should().Contain("FROM table_b");
    }

    [Fact]
    public void Fluent_UnionDistinct()
    {
        var q1 = FluentQueryBuilder.From("t1").Select("*");
        var q2 = FluentQueryBuilder.From("t2").Select("*");

        var sql = q1.UnionDistinct(q2).ToSql();
        sql.Should().Contain("UNION DISTINCT");
    }

    [Fact]
    public void Fluent_ChainedUnionAll()
    {
        var q1 = FluentQueryBuilder.From("t1").Select("id");
        var q2 = FluentQueryBuilder.From("t2").Select("id");
        var q3 = FluentQueryBuilder.From("t3").Select("id");

        var sql = q1.UnionAll(q2).UnionAll(q3).ToSql();

        var unionCount = sql.Split("UNION ALL").Length - 1;
        unionCount.Should().Be(2);
    }

    [Fact]
    public void Fluent_IntersectAll()
    {
        var q1 = FluentQueryBuilder.From("t1").Select("id");
        var q2 = FluentQueryBuilder.From("t2").Select("id");

        var sql = q1.IntersectAll(q2).ToSql();
        sql.Should().Contain("INTERSECT ALL");
    }

    [Fact]
    public void Fluent_ExceptDistinct()
    {
        var q1 = FluentQueryBuilder.From("t1").Select("id");
        var q2 = FluentQueryBuilder.From("t2").Select("id");

        var sql = q1.ExceptDistinct(q2).ToSql();
        sql.Should().Contain("EXCEPT DISTINCT");
    }

    [Fact]
    public void Fluent_InsertInto_WithColumns()
    {
        var renderer = new ClickHouseSqlRenderer();
        var node = FluentQueryBuilder.From("source")
            .Select("id", "name")
            .InsertInto("target", "id", "name");

        var sql = renderer.Render(node);
        sql.Should().Contain("INSERT INTO target (id, name)");
        sql.Should().Contain("FROM source");
    }

    [Fact]
    public void Fluent_InsertInto_WithoutColumns()
    {
        var renderer = new ClickHouseSqlRenderer();
        var node = FluentQueryBuilder.From("source")
            .Select("*")
            .InsertInto("target");

        var sql = renderer.Render(node);
        sql.Should().Contain("INSERT INTO target");
        sql.Should().Contain("SELECT *");
    }

    [Fact]
    public void Fluent_InsertInto_WithDatabase()
    {
        var renderer = new ClickHouseSqlRenderer();
        var node = FluentQueryBuilder.From("source")
            .Select("id")
            .InsertIntoDb("mydb", "target", "id");

        var sql = renderer.Render(node);
        sql.Should().Contain("INSERT INTO mydb.target (id)");
    }

    [Fact]
    public void Fluent_InsertInto_WithUnionAll()
    {
        var renderer = new ClickHouseSqlRenderer();
        var q1 = FluentQueryBuilder.From("t1").Select("id");
        var q2 = FluentQueryBuilder.From("t2").Select("id");

        var node = q1.UnionAll(q2).InsertInto("target", "id");
        var sql = renderer.Render(node);

        sql.Should().Contain("INSERT INTO target (id)");
        sql.Should().Contain("UNION ALL");
    }
}
