using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Sql.Tests;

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

    // --- AlterAction dispatch matrix ---
    // The 15 AlterAction subtypes flow through CompileAlter as a passthrough; covering each
    // here guarantees they survive that hop and end up in AlterTableNode.Actions intact.

    [Fact]
    public void CompileAlter_AddColumnAction_RendersAddColumn()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new AddColumnAction(new ColumnDefNode("created_at", new ChDateTime()))]);

        var sql = _renderer.Render(node);
        sql.Should().Contain("ADD COLUMN created_at DateTime");
    }

    [Fact]
    public void CompileAlter_ModifyColumnAction_RendersModifyColumn()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new ModifyColumnAction(new ColumnDefNode("count", new ChUInt64()))]);

        var sql = _renderer.Render(node);
        sql.Should().Contain("MODIFY COLUMN count UInt64");
    }

    [Fact]
    public void CompileAlter_RenameColumnAction_RendersRenameColumn()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new RenameColumnAction("old_col", "new_col")]);

        _renderer.Render(node).Should().Contain("RENAME COLUMN").And.Contain("old_col").And.Contain("new_col");
    }

    [Fact]
    public void CompileAlter_ModifyOrderByAction_RendersModifyOrderBy()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new ModifyOrderByAction(["ts", "id"])]);

        _renderer.Render(node).Should().Contain("MODIFY ORDER BY (ts, id)");
    }

    [Fact]
    public void CompileAlter_ModifyTtlAction_RendersModifyTtl()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new ModifyTtlAction([new TtlClause("ts + INTERVAL 90 DAY", "DELETE")])]);

        var sql = _renderer.Render(node);
        sql.Should().Contain("MODIFY TTL");
        sql.Should().Contain("ts + INTERVAL 90 DAY DELETE");
    }

    [Fact]
    public void CompileAlter_AddIndexAction_RendersAddIndex()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new AddIndexAction(new SkippingIndexDef("idx_msg", "message", "set(100)", 4))]);

        var sql = _renderer.Render(node);
        sql.Should().Contain("ADD INDEX").And.Contain("idx_msg").And.Contain("set(100)");
    }

    [Fact]
    public void CompileAlter_DropIndexAction_RendersDropIndex()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new DropIndexAction("idx_msg")]);

        _renderer.Render(node).Should().Contain("DROP INDEX").And.Contain("idx_msg");
    }

    [Fact]
    public void CompileAlter_AddProjectionAction_RendersAddProjection()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new AddProjectionAction(new ProjectionDef("proj_type", "SELECT type, count() GROUP BY type"))]);

        var sql = _renderer.Render(node);
        sql.Should().Contain("ADD PROJECTION").And.Contain("proj_type");
    }

    [Fact]
    public void CompileAlter_DropProjectionAction_RendersDropProjection()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new DropProjectionAction("proj_type")]);

        _renderer.Render(node).Should().Contain("DROP PROJECTION").And.Contain("proj_type");
    }

    [Fact]
    public void CompileAlter_ModifySettingAction_RendersModifySetting()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new ModifySettingAction("index_granularity", "4096")]);

        _renderer.Render(node).Should().Contain("MODIFY SETTING index_granularity = 4096");
    }

    [Fact]
    public void CompileAlter_ResetSettingAction_RendersResetSetting()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new ResetSettingAction("index_granularity")]);

        _renderer.Render(node).Should().Contain("RESET SETTING index_granularity");
    }

    [Fact]
    public void CompileAlter_CommentColumnAction_RendersCommentColumn()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new CommentColumnAction("payload", "now JSON-encoded")]);

        var sql = _renderer.Render(node);
        sql.Should().Contain("COMMENT COLUMN").And.Contain("payload").And.Contain("now JSON-encoded");
    }

    [Fact]
    public void CompileAlter_CommentTableAction_RendersModifyComment()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
            [new CommentTableAction("wide events table")]);

        _renderer.Render(node).Should().Contain("MODIFY COMMENT").And.Contain("wide events table");
    }

    [Fact]
    public void CompileAlter_OnCluster_PropagatesFromDdlOptions()
    {
        var compiler = new DdlCompiler(new DdlOptions { ClusterName = "prod" });
        var node = compiler.CompileAlter("db", "t",
            [new ModifySettingAction("k", "v")]);

        _renderer.Render(node).Should().Contain("ON CLUSTER 'prod'");
    }

    [Fact]
    public void CompileAlter_MultipleActions_PreservesOrder()
    {
        var node = new DdlCompiler().CompileAlter("db", "t",
        [
            new AddColumnAction(new ColumnDefNode("first", new ChString())),
            new DropColumnAction("second"),
            new RenameColumnAction("third_old", "third_new"),
        ]);

        var sql = _renderer.Render(node);
        var addPos = sql.IndexOf("ADD COLUMN first", StringComparison.Ordinal);
        var dropPos = sql.IndexOf("DROP COLUMN", StringComparison.Ordinal);
        var renamePos = sql.IndexOf("RENAME COLUMN", StringComparison.Ordinal);
        addPos.Should().BeLessThan(dropPos).And.BeGreaterThan(0);
        dropPos.Should().BeLessThan(renamePos);
    }

    // --- Column default kinds ---

    [Fact]
    public void CompileCreateTable_WithColumnDefault_Constant()
    {
        var table = new TableSchema("t",
            [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("status", new ChString(),
                    Default: new ColumnDefault(ColumnDefaultKind.Default, "'pending'"))
            ],
            new EngineSchema("MergeTree", OrderBy: ["id"]));

        var sql = _renderer.Render(new DdlCompiler().CompileCreateTable(table, "db"));
        sql.Should().Contain("status String DEFAULT 'pending'");
    }

    [Fact]
    public void CompileCreateTable_WithColumnDefault_Alias()
    {
        var table = new TableSchema("t",
            [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("legacy", new ChUInt64(),
                    Default: new ColumnDefault(ColumnDefaultKind.Alias, "id"))
            ],
            new EngineSchema("MergeTree", OrderBy: ["id"]));

        var sql = _renderer.Render(new DdlCompiler().CompileCreateTable(table, "db"));
        sql.Should().Contain("legacy UInt64 ALIAS id");
    }

    [Fact]
    public void CompileCreateTable_WithColumnDefault_Ephemeral()
    {
        var table = new TableSchema("t",
            [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("scratch", new ChUInt64(),
                    Default: new ColumnDefault(ColumnDefaultKind.Ephemeral, "0"))
            ],
            new EngineSchema("MergeTree", OrderBy: ["id"]));

        var sql = _renderer.Render(new DdlCompiler().CompileCreateTable(table, "db"));
        sql.Should().Contain("scratch UInt64 EPHEMERAL 0");
    }

    // --- DropTable IfExists variants ---

    [Fact]
    public void CompileDrop_DefaultDdlOptions_EmitsIfExists()
    {
        var sql = _renderer.Render(new DdlCompiler().CompileDrop("db", "t"));
        sql.Should().Be("DROP TABLE IF EXISTS db.t");
    }

    [Fact]
    public void CompileDrop_UseIfExistsFalse_OmitsIfExists()
    {
        var compiler = new DdlCompiler(new DdlOptions { UseIfExists = false });
        var sql = _renderer.Render(compiler.CompileDrop("db", "t"));
        sql.Should().Be("DROP TABLE db.t");
    }

    // --- MV: Populate, Columns, Comment ---

    [Fact]
    public void CompileCreateMaterializedView_WithPopulate_EmitsPopulate()
    {
        var mv = new MaterializedViewSchema(
            "mv",
            "SELECT id FROM events",
            TargetTable: "target",
            Populate: true);

        var sql = _renderer.Render(new DdlCompiler().CompileCreateMaterializedView(mv, "db"));
        sql.Should().Contain("POPULATE");
    }

    [Fact]
    public void CompileCreateMaterializedView_WithExplicitColumns_RendersColumnList()
    {
        var mv = new MaterializedViewSchema(
            "mv",
            "SELECT id, count() FROM events GROUP BY id",
            Engine: new EngineSchema("MergeTree", OrderBy: ["id"]),
            Columns: [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("c", new ChUInt64()),
            ]);

        var sql = _renderer.Render(new DdlCompiler().CompileCreateMaterializedView(mv, "db"));
        sql.Should().Contain("id UInt64");
        sql.Should().Contain("c UInt64");
    }

    // --- Dictionary: orReplace, IfNotExists, attributes, layouts ---

    [Fact]
    public void CompileCreateDictionary_OrReplaceTrue_RendersCreateOrReplace_AndSuppressesIfNotExists()
    {
        var dict = NewDictionary("d");

        var compiler = new DdlCompiler(new DdlOptions { UseIfExists = true });
        var sql = _renderer.Render(compiler.CompileCreateDictionary(dict, "db", orReplace: true));

        sql.Should().Contain("CREATE OR REPLACE DICTIONARY db.d");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    [Fact]
    public void CompileCreateDictionary_DefaultDdlOptions_EmitsIfNotExists()
    {
        var sql = _renderer.Render(new DdlCompiler().CompileCreateDictionary(NewDictionary("d"), "db"));
        sql.Should().Contain("CREATE DICTIONARY IF NOT EXISTS db.d");
    }

    [Fact]
    public void CompileCreateDictionary_UseIfExistsFalse_OmitsIfNotExists()
    {
        var compiler = new DdlCompiler(new DdlOptions { UseIfExists = false });
        var sql = _renderer.Render(compiler.CompileCreateDictionary(NewDictionary("d"), "db"));
        sql.Should().Contain("CREATE DICTIONARY db.d");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    [Fact]
    public void CompileCreateDictionary_AttributeDefaultExpression_RendersDefault()
    {
        var dict = NewDictionary("d") with
        {
            Attributes = [new DictionaryAttribute("name", new ChString(), DefaultExpression: "'unknown'")]
        };
        var sql = _renderer.Render(new DdlCompiler().CompileCreateDictionary(dict, "db"));
        sql.Should().Contain("DEFAULT 'unknown'");
    }

    [Fact]
    public void CompileCreateDictionary_MultipleAttributes_AllRendered()
    {
        var dict = NewDictionary("d") with
        {
            Attributes = [
                new DictionaryAttribute("name", new ChString()),
                new DictionaryAttribute("code", new ChUInt32()),
                new DictionaryAttribute("active", new ChUInt8()),
            ]
        };

        var sql = _renderer.Render(new DdlCompiler().CompileCreateDictionary(dict, "db"));
        sql.Should().Contain("name String");
        sql.Should().Contain("code UInt32");
        sql.Should().Contain("active UInt8");
    }

    [Fact]
    public void CompileCreateDictionary_HashedLayout_RendersLayoutHashed()
    {
        var dict = NewDictionary("d") with { Layout = new DictionaryLayout("HASHED") };
        var sql = _renderer.Render(new DdlCompiler().CompileCreateDictionary(dict, "db"));
        sql.Should().Contain("LAYOUT(HASHED())");
    }

    [Fact]
    public void CompileCreateDictionary_LayoutParameters_RenderedInsideLayoutCall()
    {
        var dict = NewDictionary("d") with
        {
            Layout = new DictionaryLayout("CACHE",
                new Dictionary<string, string> { ["SIZE_IN_CELLS"] = "1000" })
        };

        var sql = _renderer.Render(new DdlCompiler().CompileCreateDictionary(dict, "db"));
        sql.Should().Contain("LAYOUT(CACHE(");
        sql.Should().Contain("SIZE_IN_CELLS 1000");
    }

    [Fact]
    public void CompileCreateDictionary_WithComment_RendersComment()
    {
        var dict = NewDictionary("d") with { Comment = "lookup of country codes" };
        var sql = _renderer.Render(new DdlCompiler().CompileCreateDictionary(dict, "db"));
        sql.Should().Contain("COMMENT 'lookup of country codes'");
    }

    private static DictionarySchema NewDictionary(string name) => new(
        Name: name,
        PrimaryKeys: ["id"],
        Attributes: [new DictionaryAttribute("name", new ChString())],
        Source: new DictionarySourceConfig("CLICKHOUSE", new Dictionary<string, string>
        {
            ["DB"] = "src_db", ["TABLE"] = "src_t"
        }),
        Layout: new DictionaryLayout("FLAT"),
        Lifetime: new DictionaryLifetime(0, 300));
}
