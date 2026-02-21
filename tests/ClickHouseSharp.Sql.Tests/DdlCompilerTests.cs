using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;
using FluentAssertions;

namespace ClickHouseSharp.Sql.Tests;

public class DdlCompilerTests
{
    private readonly ClickHouseSqlRenderer _renderer = new();

    [Fact]
    public void CompileCreateTable_MergeTree()
    {
        var table = new TableSchema(
            "events",
            [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("name", new ChString()),
                new ColumnSchema("ts", new ChDateTime())
            ],
            new EngineSchema("MergeTree", OrderBy: ["id"])
        );

        var compiler = new DdlCompiler();
        var node = compiler.CompileCreateTable(table, "test_db");
        var sql = _renderer.Render(node);

        sql.Should().Contain("CREATE TABLE IF NOT EXISTS test_db.events");
        sql.Should().Contain("ENGINE = MergeTree()");
        sql.Should().Contain("ORDER BY (id)");
    }

    [Fact]
    public void CompileCreateTable_ReplacingMergeTree_WithPartitioning()
    {
        var table = new TableSchema(
            "user_events",
            [
                new ColumnSchema("event_id", new ChUuid()),
                new ColumnSchema("user_id", new ChUInt64()),
                new ColumnSchema("created_at", new ChDateTime64(3))
            ],
            new EngineSchema(
                "ReplacingMergeTree",
                EngineArgs: ["created_at"],
                OrderBy: ["user_id", "event_id"],
                PartitionBy: ["toYYYYMM(created_at)"]
            )
        );

        var compiler = new DdlCompiler();
        var sql = _renderer.Render(compiler.CompileCreateTable(table, "analytics"));

        sql.Should().Contain("ENGINE = ReplacingMergeTree(created_at)");
        sql.Should().Contain("ORDER BY (user_id, event_id)");
        sql.Should().Contain("PARTITION BY (toYYYYMM(created_at))");
    }

    [Fact]
    public void CompileCreateTable_WithIndexes()
    {
        var table = new TableSchema(
            "logs",
            [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("message", new ChString())
            ],
            new EngineSchema("MergeTree", OrderBy: ["id"]),
            Indexes: [new SkippingIndexDef("idx_msg", "message", "set(100)", 4)]
        );

        var compiler = new DdlCompiler();
        var sql = _renderer.Render(compiler.CompileCreateTable(table, "db"));

        sql.Should().Contain("INDEX idx_msg message TYPE set(100) GRANULARITY 4");
    }

    [Fact]
    public void CompileCreateTable_WithProjections()
    {
        var table = new TableSchema(
            "events",
            [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("type", new ChString())
            ],
            new EngineSchema("MergeTree", OrderBy: ["id"]),
            Projections: [new ProjectionDef("proj_type", "SELECT type, count() GROUP BY type")]
        );

        var compiler = new DdlCompiler();
        var sql = _renderer.Render(compiler.CompileCreateTable(table, "db"));

        sql.Should().Contain("PROJECTION proj_type (SELECT type, count() GROUP BY type)");
    }

    [Fact]
    public void CompileCreateTable_WithTtl()
    {
        var table = new TableSchema(
            "logs",
            [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("ts", new ChDateTime())
            ],
            new EngineSchema("MergeTree", OrderBy: ["id"],
                Ttl: [new TtlClause("ts + INTERVAL 30 DAY", "DELETE")])
        );

        var compiler = new DdlCompiler();
        var sql = _renderer.Render(compiler.CompileCreateTable(table, "db"));

        sql.Should().Contain("TTL ts + INTERVAL 30 DAY DELETE");
    }

    [Fact]
    public void CompileCreateTable_OnCluster()
    {
        var table = new TableSchema(
            "t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"])
        );

        var compiler = new DdlCompiler(new DdlOptions { ClusterName = "prod" });
        var sql = _renderer.Render(compiler.CompileCreateTable(table, "db"));

        sql.Should().Contain("ON CLUSTER 'prod'");
    }

    [Fact]
    public void CompileCreateTable_WithSettings()
    {
        var table = new TableSchema(
            "t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"],
                Settings: new Dictionary<string, string> { ["index_granularity"] = "4096" })
        );

        var compiler = new DdlCompiler();
        var sql = _renderer.Render(compiler.CompileCreateTable(table, "db"));

        sql.Should().Contain("SETTINGS index_granularity = 4096");
    }

    [Fact]
    public void CompileCreateDatabase_MultipleeTables()
    {
        var db = new DatabaseSchema("mydb", [
            new TableSchema("t1", [new ColumnSchema("id", new ChUInt64())], new EngineSchema("MergeTree", OrderBy: ["id"])),
            new TableSchema("t2", [new ColumnSchema("id", new ChUInt64())], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var compiler = new DdlCompiler();
        var nodes = compiler.CompileCreateDatabase(db);

        nodes.Should().HaveCount(2);
        nodes[0].Table.Should().Be("t1");
        nodes[1].Table.Should().Be("t2");
    }

    [Fact]
    public void CompileDrop()
    {
        var compiler = new DdlCompiler();
        var node = compiler.CompileDrop("db", "old_table");
        var sql = _renderer.Render(node);

        sql.Should().Be("DROP TABLE IF EXISTS db.old_table");
    }

    [Fact]
    public void CompileDrop_OnCluster()
    {
        var compiler = new DdlCompiler(new DdlOptions { ClusterName = "c1" });
        var sql = _renderer.Render(compiler.CompileDrop("db", "t"));

        sql.Should().Contain("ON CLUSTER 'c1'");
    }

    [Fact]
    public void CompileAlter()
    {
        var compiler = new DdlCompiler();
        var node = compiler.CompileAlter("db", "t", [
            new AddColumnAction(new ColumnDefNode("new_col", new ChString())),
            new DropColumnAction("old_col")
        ]);

        var sql = _renderer.Render(node);
        sql.Should().Contain("ALTER TABLE db.t");
        sql.Should().Contain("ADD COLUMN new_col String");
        sql.Should().Contain("DROP COLUMN old_col");
    }

    [Fact]
    public void CompileCreateTable_WithColumnDefaults()
    {
        var table = new TableSchema(
            "t",
            [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("computed", new ChUInt64(),
                    Default: new ColumnDefault(ColumnDefaultKind.Materialized, "id * 2"))
            ],
            new EngineSchema("MergeTree", OrderBy: ["id"])
        );

        var compiler = new DdlCompiler();
        var sql = _renderer.Render(compiler.CompileCreateTable(table, "db"));

        sql.Should().Contain("computed UInt64 MATERIALIZED id * 2");
    }

    [Fact]
    public void CompileCreateTable_WithCodec()
    {
        var table = new TableSchema(
            "t",
            [
                new ColumnSchema("data", new ChString(), Codec: "ZSTD(3)")
            ],
            new EngineSchema("MergeTree", OrderBy: ["data"])
        );

        var compiler = new DdlCompiler();
        var sql = _renderer.Render(compiler.CompileCreateTable(table, "db"));

        sql.Should().Contain("CODEC(ZSTD(3))");
    }

    // --- Materialized View tests ---

    [Fact]
    public void CompileCreateMaterializedView_WithTargetTable()
    {
        var mv = new MaterializedViewSchema(
            "mv_daily",
            "SELECT toDate(ts) AS day, count() AS cnt FROM events GROUP BY day",
            TargetTable: "events_daily"
        );

        var compiler = new DdlCompiler();
        var node = compiler.CompileCreateMaterializedView(mv, "test_db");
        var sql = _renderer.Render(node);

        sql.Should().Contain("CREATE MATERIALIZED VIEW IF NOT EXISTS test_db.mv_daily");
        sql.Should().Contain("TO events_daily");
        sql.Should().Contain("AS SELECT");
    }

    [Fact]
    public void CompileCreateMaterializedView_WithEngine()
    {
        var mv = new MaterializedViewSchema(
            "mv_daily",
            "SELECT toDate(ts) AS day, count() AS cnt FROM events GROUP BY day",
            Engine: new EngineSchema("SummingMergeTree", OrderBy: ["day"])
        );

        var compiler = new DdlCompiler();
        var sql = _renderer.Render(compiler.CompileCreateMaterializedView(mv, "db"));

        sql.Should().Contain("ENGINE = SummingMergeTree()");
        sql.Should().Contain("ORDER BY (day)");
    }

    [Fact]
    public void CompileDropMaterializedView()
    {
        var compiler = new DdlCompiler();
        var node = compiler.CompileDropMaterializedView("db", "mv_daily");
        var sql = _renderer.Render(node);

        sql.Should().Be("DROP VIEW IF EXISTS db.mv_daily");
    }

    [Fact]
    public void CompileCreateMaterializedView_WithCluster()
    {
        var mv = new MaterializedViewSchema("mv_daily", "SELECT 1", TargetTable: "target");
        var compiler = new DdlCompiler(new DdlOptions { ClusterName = "prod" });
        var sql = _renderer.Render(compiler.CompileCreateMaterializedView(mv, "db"));

        sql.Should().Contain("ON CLUSTER 'prod'");
    }

    [Fact]
    public void CompileAlterMaterializedViewQuery()
    {
        var compiler = new DdlCompiler();
        var node = compiler.CompileAlterMaterializedViewQuery("db", "mv_daily", "SELECT 1");
        var sql = _renderer.Render(node);

        sql.Should().Contain("ALTER TABLE db.mv_daily");
        sql.Should().Contain("MODIFY QUERY SELECT 1");
    }

    // --- Dictionary tests ---

    [Fact]
    public void CompileCreateDictionary_Basic()
    {
        var dict = new DictionarySchema(
            "country_codes",
            ["id"],
            [new DictionaryAttribute("name", new ChString())],
            new DictionarySourceConfig("CLICKHOUSE", new Dictionary<string, string>
            {
                ["HOST"] = "localhost", ["PORT"] = "9000", ["DB"] = "db", ["TABLE"] = "countries"
            }),
            new DictionaryLayout("FLAT"),
            new DictionaryLifetime(0, 300)
        );

        var compiler = new DdlCompiler();
        var node = compiler.CompileCreateDictionary(dict, "test_db");
        var sql = _renderer.Render(node);

        sql.Should().Contain("CREATE DICTIONARY IF NOT EXISTS test_db.country_codes");
        sql.Should().Contain("PRIMARY KEY id");
        sql.Should().Contain("SOURCE(CLICKHOUSE(");
        sql.Should().Contain("LAYOUT(FLAT())");
        sql.Should().Contain("LIFETIME(MIN 0 MAX 300)");
    }

    [Fact]
    public void CompileCreateDictionary_WithCluster()
    {
        var dict = new DictionarySchema(
            "dict1",
            ["id"],
            [new DictionaryAttribute("val", new ChString())],
            new DictionarySourceConfig("CLICKHOUSE", new Dictionary<string, string>
            {
                ["DB"] = "db", ["TABLE"] = "t"
            }),
            new DictionaryLayout("HASHED"),
            new DictionaryLifetime(60, 120)
        );

        var compiler = new DdlCompiler(new DdlOptions { ClusterName = "prod" });
        var sql = _renderer.Render(compiler.CompileCreateDictionary(dict, "db"));

        sql.Should().Contain("ON CLUSTER 'prod'");
    }

    [Fact]
    public void CompileDropDictionary()
    {
        var compiler = new DdlCompiler();
        var node = compiler.CompileDropDictionary("db", "old_dict");
        var sql = _renderer.Render(node);

        sql.Should().Be("DROP DICTIONARY IF EXISTS db.old_dict");
    }

    [Fact]
    public void CompileCreateTable_OnCluster_PerTableOverridesDdlOptions()
    {
        var table = new TableSchema(
            "t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("ReplicatedMergeTree",
                EngineArgs: ["/clickhouse/tables/{shard}/{database}/{table}", "{replica}"],
                OrderBy: ["id"]),
            OnCluster: "per_table_cluster"
        );

        var compiler = new DdlCompiler(new DdlOptions { ClusterName = "global_cluster" });
        var sql = _renderer.Render(compiler.CompileCreateTable(table, "db"));

        sql.Should().Contain("ON CLUSTER 'per_table_cluster'");
        sql.Should().NotContain("global_cluster");
    }

    [Fact]
    public void CompileCreateTable_OnCluster_FallsBackToDdlOptions()
    {
        var table = new TableSchema(
            "t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("ReplicatedMergeTree",
                EngineArgs: ["/clickhouse/tables/{shard}/{database}/{table}", "{replica}"],
                OrderBy: ["id"])
        );

        var compiler = new DdlCompiler(new DdlOptions { ClusterName = "global_cluster" });
        var sql = _renderer.Render(compiler.CompileCreateTable(table, "db"));

        sql.Should().Contain("ON CLUSTER 'global_cluster'");
    }

    [Fact]
    public void CompileCreateMaterializedView_OnCluster_PerViewOverridesDdlOptions()
    {
        var mv = new MaterializedViewSchema(
            "mv_test",
            "SELECT 1",
            Engine: new EngineSchema("ReplicatedMergeTree",
                EngineArgs: ["/clickhouse/tables/{shard}/{database}/{table}", "{replica}"],
                OrderBy: ["id"]),
            OnCluster: "per_view_cluster"
        );

        var compiler = new DdlCompiler(new DdlOptions { ClusterName = "global_cluster" });
        var sql = _renderer.Render(compiler.CompileCreateMaterializedView(mv, "db"));

        sql.Should().Contain("ON CLUSTER 'per_view_cluster'");
        sql.Should().NotContain("global_cluster");
    }
}
