using ClickHouseSharp.Introspection;
using FluentAssertions;

namespace ClickHouseSharp.Introspection.Tests;

public class CreateTableParserTests
{
    [Fact]
    public void Parse_NoSettingsNoTtl()
    {
        var query = "CREATE TABLE db.t (id UInt64) ENGINE = MergeTree() ORDER BY (id)";
        var result = CreateTableParser.ParseEngineClause(query);

        result.Settings.Should().BeNull();
        result.Ttl.Should().BeNull();
    }

    [Fact]
    public void Parse_WithSettings()
    {
        var query = "CREATE TABLE db.t (id UInt64) ENGINE = MergeTree() ORDER BY (id) SETTINGS index_granularity = 8192, min_bytes_for_wide_part = 0";
        var result = CreateTableParser.ParseEngineClause(query);

        result.Settings.Should().NotBeNull();
        result.Settings!["index_granularity"].Should().Be("8192");
        result.Settings["min_bytes_for_wide_part"].Should().Be("0");
    }

    [Fact]
    public void Parse_WithTtl()
    {
        var query = "CREATE TABLE db.t (id UInt64, ts DateTime) ENGINE = MergeTree() ORDER BY (id) TTL ts + INTERVAL 30 DAY DELETE";
        var result = CreateTableParser.ParseEngineClause(query);

        result.Ttl.Should().NotBeNull();
        result.Ttl.Should().HaveCount(1);
        result.Ttl![0].Expression.Should().Be("ts + INTERVAL 30 DAY");
        result.Ttl[0].Action.Should().Be("DELETE");
    }

    [Fact]
    public void Parse_WithTtlAndSettings()
    {
        var query = "CREATE TABLE db.t (id UInt64, ts DateTime) ENGINE = MergeTree() ORDER BY (id) TTL ts + INTERVAL 30 DAY DELETE SETTINGS index_granularity = 4096";
        var result = CreateTableParser.ParseEngineClause(query);

        result.Ttl.Should().NotBeNull();
        result.Ttl![0].Expression.Should().Be("ts + INTERVAL 30 DAY");
        result.Settings.Should().NotBeNull();
        result.Settings!["index_granularity"].Should().Be("4096");
    }

    [Fact]
    public void Parse_TtlWithoutAction()
    {
        var query = "CREATE TABLE db.t (id UInt64, ts DateTime) ENGINE = MergeTree() ORDER BY (id) TTL ts + INTERVAL 1 HOUR";
        var result = CreateTableParser.ParseEngineClause(query);

        result.Ttl.Should().NotBeNull();
        result.Ttl![0].Expression.Should().Be("ts + INTERVAL 1 HOUR");
        result.Ttl[0].Action.Should().BeNull();
    }

    [Fact]
    public void Parse_ReplacingMergeTree()
    {
        var query = "CREATE TABLE db.t (id UInt64, ver UInt64) ENGINE = ReplacingMergeTree(ver) ORDER BY (id)";
        var result = CreateTableParser.ParseEngineClause(query);

        result.Settings.Should().BeNull();
        result.Ttl.Should().BeNull();
    }

    [Fact]
    public void Parse_MultipleSettings()
    {
        var query = "CREATE TABLE db.t (id UInt64) ENGINE = MergeTree() ORDER BY (id) SETTINGS index_granularity = 8192, merge_with_ttl_timeout = 3600, max_compress_block_size = 65536";
        var result = CreateTableParser.ParseEngineClause(query);

        result.Settings.Should().HaveCount(3);
    }

    // --- Materialized View parsing tests ---

    [Fact]
    public void ParseMaterializedView_WithTargetTable()
    {
        var query = "CREATE MATERIALIZED VIEW db.mv_daily TO db.events_daily AS SELECT toDate(ts) AS day, count() AS cnt FROM events GROUP BY day";
        var result = CreateTableParser.ParseMaterializedView(query);

        result.TargetTable.Should().Be("db.events_daily");
        result.SelectQuery.Should().Contain("SELECT toDate(ts)");
        result.Engine.Should().BeNull();
    }

    [Fact]
    public void ParseMaterializedView_WithEngine()
    {
        var query = "CREATE MATERIALIZED VIEW db.mv_daily ENGINE = SummingMergeTree() ORDER BY (day) AS SELECT toDate(ts) AS day, count() AS cnt FROM events GROUP BY day";
        var result = CreateTableParser.ParseMaterializedView(query);

        result.Engine.Should().NotBeNull();
        result.Engine!.EngineName.Should().Be("SummingMergeTree");
        result.Engine.OrderBy.Should().Contain("day");
        result.SelectQuery.Should().Contain("SELECT toDate(ts)");
        result.TargetTable.Should().BeNull();
    }

    [Fact]
    public void ParseMaterializedView_WithPopulate()
    {
        var query = "CREATE MATERIALIZED VIEW db.mv_daily ENGINE = MergeTree() ORDER BY (id) POPULATE AS SELECT 1";
        var result = CreateTableParser.ParseMaterializedView(query);

        result.Populate.Should().BeTrue();
    }

    [Fact]
    public void ParseMaterializedView_WithoutPopulate()
    {
        var query = "CREATE MATERIALIZED VIEW db.mv_daily TO db.target AS SELECT 1";
        var result = CreateTableParser.ParseMaterializedView(query);

        result.Populate.Should().BeFalse();
    }

    [Fact]
    public void ParseMaterializedView_WithEngine_NoParens()
    {
        // CH 25.3+ omits empty parentheses from engine names
        var query = "CREATE MATERIALIZED VIEW db.mv_daily ENGINE = SummingMergeTree ORDER BY (day) AS SELECT toDate(ts) AS day, count() AS cnt FROM events GROUP BY day";
        var result = CreateTableParser.ParseMaterializedView(query);

        result.Engine.Should().NotBeNull();
        result.Engine!.EngineName.Should().Be("SummingMergeTree");
        result.Engine.OrderBy.Should().Contain("day");
        result.SelectQuery.Should().Contain("SELECT toDate(ts)");
    }

    [Fact]
    public void ParseMaterializedView_WithColumnList_NoParens()
    {
        // CH 25.3 create_table_query format: includes column list and no engine parens
        var query = "CREATE MATERIALIZED VIEW test_mv_debug.events_daily_engine (`day` Date, `user_id` UInt64, `event_count` UInt64) ENGINE = SummingMergeTree ORDER BY (day, user_id) SETTINGS index_granularity = 8192 AS SELECT toDate(created_at) AS day, user_id, count() AS event_count FROM test_mv_debug.raw_events GROUP BY day, user_id";

        var result = CreateTableParser.ParseMaterializedView(query);

        result.Engine.Should().NotBeNull();
        result.Engine!.EngineName.Should().Be("SummingMergeTree");
        result.Engine.OrderBy.Should().BeEquivalentTo(["day", "user_id"]);
        result.SelectQuery.Should().Contain("toDate(created_at)");
    }

    // --- Fix 7: Parser robustness ---

    [Fact]
    public void ParseEngineClause_QuotedStringWithCommaInSettings()
    {
        var query = "CREATE TABLE db.t (id UInt64) ENGINE = MergeTree() ORDER BY (id) SETTINGS url = 'http://x?a=1,b=2', index_granularity = 8192";
        var result = CreateTableParser.ParseEngineClause(query);

        result.Settings.Should().NotBeNull();
        result.Settings!["url"].Should().Be("'http://x?a=1,b=2'");
        result.Settings["index_granularity"].Should().Be("8192");
    }

    [Fact]
    public void ParseMaterializedView_NestedFunctionsInOrderBy()
    {
        var query = "CREATE MATERIALIZED VIEW db.mv ENGINE = MergeTree() ORDER BY (toDate(func(a, b)), c) AS SELECT 1";
        var result = CreateTableParser.ParseMaterializedView(query);

        result.Engine.Should().NotBeNull();
        result.Engine!.OrderBy.Should().HaveCount(2);
        result.Engine.OrderBy[0].Should().Be("toDate(func(a, b))");
        result.Engine.OrderBy[1].Should().Be("c");
    }

    [Fact]
    public void ParseMaterializedView_EngineWithNestedParens()
    {
        var query = "CREATE MATERIALIZED VIEW db.mv ENGINE = ReplacingMergeTree(toUnixTimestamp(updated_at)) ORDER BY (id) AS SELECT 1";
        var result = CreateTableParser.ParseMaterializedView(query);

        result.Engine.Should().NotBeNull();
        result.Engine!.EngineName.Should().Be("ReplacingMergeTree");
        result.SelectQuery.Should().Be("SELECT 1");
    }
}
