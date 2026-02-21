using FluentAssertions;
using ClickHouseSharp.Query;
using ClickHouseSharp.Sql;
using Xunit;
using ChQuery = ClickHouseSharp.Query.Query;

namespace ClickHouseSharp.Query.Tests;

public sealed class WindowFunctionTests
{
    public class Event
    {
        public int EventId { get; set; }
        public string EventName { get; set; } = "";
        public int UserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public double Amount { get; set; }
    }

    // ── LINQ window function tests ──

    [Fact]
    public void RowNumber_OverPartitionByOrderByDesc()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { Rn = Ch.RowNumber().OverPartitionByOrderByDesc(e.UserId, e.CreatedAt) })
            .ToSql();

        sql.Should().Contain("row_number() OVER (PARTITION BY user_id ORDER BY created_at DESC)");
    }

    [Fact]
    public void Rank_OverOrderBy()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { R = Ch.Rank().OverOrderBy(e.Amount) })
            .ToSql();

        sql.Should().Contain("rank() OVER (ORDER BY amount ASC)");
    }

    [Fact]
    public void DenseRank_OverPartitionBy()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { Dr = Ch.DenseRank().OverPartitionBy(e.UserId) })
            .ToSql();

        sql.Should().Contain("dense_rank() OVER (PARTITION BY user_id)");
    }

    [Fact]
    public void RowNumber_Over_EmptySpec()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { Rn = Ch.RowNumber().Over() })
            .ToSql();

        sql.Should().Contain("row_number() OVER ()");
    }

    [Fact]
    public void Lag_OverOrderByDesc()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { Prev = Ch.Lag(e.Amount, 1).OverOrderByDesc(e.CreatedAt) })
            .ToSql();

        sql.Should().Contain("lag(amount, 1) OVER (ORDER BY created_at DESC)");
    }

    [Fact]
    public void Lead_OverPartitionByOrderBy()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { Next = Ch.Lead(e.Amount, 1).OverPartitionByOrderBy(e.UserId, e.CreatedAt) })
            .ToSql();

        sql.Should().Contain("lead(amount, 1) OVER (PARTITION BY user_id ORDER BY created_at ASC)");
    }

    [Fact]
    public void FirstValue_OverPartitionByOrderBy()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { First = Ch.FirstValue(e.EventName).OverPartitionByOrderBy(e.UserId, e.CreatedAt) })
            .ToSql();

        sql.Should().Contain("first_value(event_name) OVER (PARTITION BY user_id ORDER BY created_at ASC)");
    }

    [Fact]
    public void Ntile_OverOrderBy()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { Bucket = Ch.Ntile(4).OverOrderBy(e.Amount) })
            .ToSql();

        sql.Should().Contain("ntile(4) OVER (ORDER BY amount ASC)");
    }

    // ── Fluent window function tests ──

    [Fact]
    public void Fluent_SelectWindow_RowNumber()
    {
        var sql = FluentQueryBuilder.From("events")
            .SelectWindow("row_number", w => w.PartitionBy("user_id").OrderByDesc("created_at"), "rn")
            .ToSql();

        sql.Should().Contain("row_number() OVER (PARTITION BY user_id ORDER BY created_at DESC) AS rn");
    }

    [Fact]
    public void Fluent_SelectWindow_WithFrame()
    {
        var sql = FluentQueryBuilder.From("events")
            .Select("user_id")
            .SelectWindow("sum", [new ColumnRefNode("amount")],
                w => w
                    .PartitionBy("user_id")
                    .OrderBy("created_at")
                    .RowsBetween(FrameBounds.UnboundedPreceding(), FrameBounds.CurrentRow()),
                "running_total")
            .ToSql();

        sql.Should().Contain("sum(amount) OVER (PARTITION BY user_id ORDER BY created_at ASC ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS running_total");
    }

    [Fact]
    public void Fluent_SelectWindow_EmptyOver()
    {
        var sql = FluentQueryBuilder.From("events")
            .SelectWindow("row_number", _ => { }, "rn")
            .ToSql();

        sql.Should().Contain("row_number() OVER () AS rn");
    }
}
