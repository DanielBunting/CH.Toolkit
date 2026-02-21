using FluentAssertions;
using ClickHouseSharp.Query;
using Xunit;
using ChQuery = ClickHouseSharp.Query.Query;

namespace ClickHouseSharp.Query.Tests;

public sealed class ChFunctionsTests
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
    public void Uniq_TranslatesToUniq()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { U = Ch.UniqExact(e.UserId) })
            .ToSql();

        sql.Should().Contain("uniqExact(user_id)");
    }

    [Fact]
    public void CountIf_TranslatesToCountIf()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { C = Ch.CountIf(e.UserId > 0) })
            .ToSql();

        sql.Should().Contain("countIf");
    }

    [Fact]
    public void ToDate_TranslatesToToDate()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { D = Ch.ToDate(e.CreatedAt) })
            .ToSql();

        sql.Should().Contain("toDate(created_at)");
    }

    [Fact]
    public void Today_TranslatesToToday()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { T = Ch.Today() })
            .ToSql();

        sql.Should().Contain("today()");
    }

    [Fact]
    public void ToStartOfHour_Translates()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { H = Ch.ToStartOfHour(e.CreatedAt) })
            .ToSql();

        sql.Should().Contain("toStartOfHour(created_at)");
    }

    [Fact]
    public void If_TranslatesToIf()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { R = Ch.If(e.UserId > 0, "yes", "no") })
            .ToSql();

        sql.Should().Contain("if(");
    }

    [Fact]
    public void Has_TranslatesToHas()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => Ch.Has(new[] { "a", "b" }, "test"))
            .ToSql();

        sql.Should().Contain("has(");
    }

    [Fact]
    public void DictGet_TranslatesToDictGet()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { V = Ch.DictGet<string>("dict", "attr", e.UserId) })
            .ToSql();

        sql.Should().Contain("dictGet('dict', 'attr', user_id)");
    }

    [Fact]
    public void DictHas_TranslatesToDictHas()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => Ch.DictHas("dict", e.UserId))
            .ToSql();

        sql.Should().Contain("dictHas('dict', user_id)");
    }

    [Fact]
    public void Raw_PassesThroughSql()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { V = Ch.Raw<int>("custom_func()") })
            .ToSql();

        sql.Should().Contain("custom_func()");
    }

    [Fact]
    public void RawCondition_InWhere()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => Ch.RawCondition("custom_check()"))
            .ToSql();

        sql.Should().Contain("WHERE custom_check()");
    }

    [Fact]
    public void ArgMin_TranslatesToArgMin()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { V = Ch.ArgMin(e.EventName, e.CreatedAt) })
            .ToSql();

        sql.Should().Contain("argMin(event_name, created_at)");
    }

    [Fact]
    public void GroupArray_TranslatesToGroupArray()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { A = Ch.GroupArray(e.UserId) })
            .ToSql();

        sql.Should().Contain("groupArray(user_id)");
    }

    [Fact]
    public void Now_TranslatesToNow()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => new { N = Ch.Now() })
            .ToSql();

        sql.Should().Contain("now()");
    }
}
