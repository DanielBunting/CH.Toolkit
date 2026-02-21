using FluentAssertions;
using ClickHouseSharp.Query;
using Xunit;
using ChQuery = ClickHouseSharp.Query.Query;

namespace ClickHouseSharp.Query.Tests;

public sealed class ClickHouseExtensionTests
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

    [Fact]
    public void Prewhere_GeneratesPrewhereClause()
    {
        var sql = ChQuery.From<Event>()
            .Prewhere(e => e.EventType == "click")
            .ToSql();

        sql.Should().Contain("PREWHERE");
    }

    [Fact]
    public void Final_AttachesToFrom()
    {
        var sql = ChQuery.From<Event>()
            .Final()
            .ToSql();

        sql.Should().Contain("FROM event FINAL");
    }

    [Fact]
    public void Sample_AttachesToFrom()
    {
        var sql = ChQuery.From<Event>()
            .Sample(0.1)
            .ToSql();

        sql.Should().Contain("FROM event SAMPLE 0.1");
    }

    [Fact]
    public void Sample_WithOffset()
    {
        var sql = ChQuery.From<Event>()
            .Sample(0.1, 0.5)
            .ToSql();

        sql.Should().Contain("SAMPLE 0.1 OFFSET 0.5");
    }

    [Fact]
    public void Final_And_Sample_Together()
    {
        var sql = ChQuery.From<Event>()
            .Final()
            .Sample(0.1)
            .ToSql();

        sql.Should().Contain("FROM event FINAL SAMPLE");
    }

    [Fact]
    public void LimitBy_GeneratesClause()
    {
        var sql = ChQuery.From<Event>()
            .LimitBy(5, e => e.UserId)
            .ToSql();

        sql.Should().Contain("LIMIT 5 BY user_id");
    }

    [Fact]
    public void WithTotals_GeneratesModifier()
    {
        var sql = ChQuery.From<Event>()
            .GroupBy(e => e.UserId)
            .WithTotals()
            .ToSql();

        sql.Should().Contain("WITH TOTALS");
    }

    [Fact]
    public void WithRollup_GeneratesModifier()
    {
        // WithRollup is called before GroupBy since it only has IClickHouseQueryable<T> overload
        var sql = ChQuery.From<Event>()
            .WithRollup()
            .GroupBy(e => e.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToSql();

        sql.Should().Contain("WITH ROLLUP");
    }

    [Fact]
    public void WithCube_GeneratesModifier()
    {
        var sql = ChQuery.From<Event>()
            .WithCube()
            .GroupBy(e => e.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToSql();

        sql.Should().Contain("WITH CUBE");
    }

    [Fact]
    public void ArrayJoin_GeneratesArrayJoin()
    {
        var sql = ChQuery.From<Event>()
            .ArrayJoin(e => e.EventName)
            .ToSql();

        sql.Should().Contain("ARRAY JOIN event_name");
    }

    [Fact]
    public void LeftArrayJoin_GeneratesLeftArrayJoin()
    {
        var sql = ChQuery.From<Event>()
            .LeftArrayJoin(e => e.EventName)
            .ToSql();

        sql.Should().Contain("LEFT ARRAY JOIN");
    }

    [Fact]
    public void Setting_GeneratesSettingsClause()
    {
        var sql = ChQuery.From<Event>()
            .Setting("max_threads", "4")
            .ToSql();

        sql.Should().Contain("SETTINGS max_threads = 4");
    }

    [Fact]
    public void MultipleSettings_CombineCorrectly()
    {
        var sql = ChQuery.From<Event>()
            .Setting("max_threads", "4")
            .Setting("max_memory_usage", "1000000")
            .ToSql();

        sql.Should().Contain("SETTINGS");
        sql.Should().Contain("max_threads");
        sql.Should().Contain("max_memory_usage");
    }

    [Fact]
    public void DistinctOn_GeneratesDistinctOn()
    {
        var sql = ChQuery.From<Event>()
            .DistinctOn(e => e.UserId)
            .ToSql();

        sql.Should().Contain("SELECT DISTINCT ON");
    }

    [Fact]
    public void ClauseOrder_MatchesClickHouseSyntax()
    {
        var sql = ChQuery.From<Event>()
            .Prewhere(e => e.EventType == "click")
            .Where(e => e.UserId > 0)
            .Final()
            .OrderBy(e => e.CreatedAt)
            .Take(100)
            .LimitBy(5, e => e.UserId)
            .Setting("max_threads", "4")
            .ToSql();

        var prewhereIndex = sql.IndexOf("PREWHERE", StringComparison.Ordinal);
        var whereIndex = sql.IndexOf("WHERE", StringComparison.Ordinal);
        var orderByIndex = sql.IndexOf("ORDER BY", StringComparison.Ordinal);
        var limitIndex = sql.IndexOf("LIMIT", StringComparison.Ordinal);

        prewhereIndex.Should().BeLessThan(whereIndex);
        whereIndex.Should().BeLessThan(orderByIndex);
        orderByIndex.Should().BeLessThan(limitIndex);
    }
}
