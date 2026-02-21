using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;
using FluentAssertions;

namespace ClickHouseSharp.Sql.Tests;

public class ClickHouseSqlRendererTests
{
    private readonly ClickHouseSqlRenderer _renderer = new();

    [Fact]
    public void CreateTable_Simple_MergeTree()
    {
        var node = new CreateTableNode(
            Database: "test_db",
            Table: "events",
            Columns:
            [
                new ColumnDefNode("id", new ChUInt64()),
                new ColumnDefNode("name", new ChString()),
                new ColumnDefNode("created_at", new ChDateTime())
            ],
            Engine: new EngineClause("MergeTree", OrderBy: ["id"])
        );

        var sql = _renderer.Render(node);
        sql.Should().Contain("CREATE TABLE test_db.events");
        sql.Should().Contain("id UInt64");
        sql.Should().Contain("name String");
        sql.Should().Contain("created_at DateTime");
        sql.Should().Contain("ENGINE = MergeTree()");
        sql.Should().Contain("ORDER BY (id)");
    }

    [Fact]
    public void CreateTable_IfNotExists()
    {
        var node = new CreateTableNode(
            Database: "db",
            Table: "t",
            Columns: [new ColumnDefNode("id", new ChUInt64())],
            Engine: new EngineClause("MergeTree", OrderBy: ["id"]),
            IfNotExists: true
        );

        _renderer.Render(node).Should().Contain("CREATE TABLE IF NOT EXISTS db.t");
    }

    [Fact]
    public void CreateTable_OnCluster()
    {
        var node = new CreateTableNode(
            Database: "db",
            Table: "t",
            Columns: [new ColumnDefNode("id", new ChUInt64())],
            Engine: new EngineClause("MergeTree", OrderBy: ["id"]),
            OnCluster: "prod_cluster"
        );

        _renderer.Render(node).Should().Contain("ON CLUSTER 'prod_cluster'");
    }

    [Fact]
    public void CreateTable_WithAllEngineOptions()
    {
        var node = new CreateTableNode(
            Database: "db",
            Table: "t",
            Columns: [new ColumnDefNode("id", new ChUInt64()), new ColumnDefNode("ts", new ChDateTime())],
            Engine: new EngineClause(
                "ReplacingMergeTree",
                EngineArgs: ["ts"],
                OrderBy: ["id"],
                PartitionBy: ["toYYYYMM(ts)"],
                PrimaryKey: "id",
                SampleBy: "id",
                Settings: ["index_granularity = 8192"],
                Ttl: [new TtlClause("ts + INTERVAL 30 DAY", "DELETE")]
            )
        );

        var sql = _renderer.Render(node);
        sql.Should().Contain("ENGINE = ReplacingMergeTree(ts)");
        sql.Should().Contain("ORDER BY (id)");
        sql.Should().Contain("PARTITION BY (toYYYYMM(ts))");
        sql.Should().Contain("PRIMARY KEY id");
        sql.Should().Contain("SAMPLE BY id");
        sql.Should().Contain("TTL ts + INTERVAL 30 DAY DELETE");
        sql.Should().Contain("SETTINGS index_granularity = 8192");
    }

    [Fact]
    public void CreateTable_WithColumnDefaults()
    {
        var node = new CreateTableNode(
            Database: "db",
            Table: "t",
            Columns:
            [
                new ColumnDefNode("id", new ChUInt64()),
                new ColumnDefNode("val", new ChString(), Default: new ColumnDefault(ColumnDefaultKind.Default, "'hello'")),
                new ColumnDefNode("computed", new ChUInt64(), Default: new ColumnDefault(ColumnDefaultKind.Materialized, "id * 2")),
                new ColumnDefNode("aliased", new ChString(), Default: new ColumnDefault(ColumnDefaultKind.Alias, "val"))
            ],
            Engine: new EngineClause("MergeTree", OrderBy: ["id"])
        );

        var sql = _renderer.Render(node);
        sql.Should().Contain("val String DEFAULT 'hello'");
        sql.Should().Contain("computed UInt64 MATERIALIZED id * 2");
        sql.Should().Contain("aliased String ALIAS val");
    }

    [Fact]
    public void CreateTable_WithCodecAndTtl()
    {
        var node = new CreateTableNode(
            Database: "db",
            Table: "t",
            Columns:
            [
                new ColumnDefNode("id", new ChUInt64()),
                new ColumnDefNode("data", new ChString(), Codec: "ZSTD(3)"),
                new ColumnDefNode("ts", new ChDateTime(), TtlExpression: "ts + INTERVAL 1 DAY")
            ],
            Engine: new EngineClause("MergeTree", OrderBy: ["id"])
        );

        var sql = _renderer.Render(node);
        sql.Should().Contain("data String CODEC(ZSTD(3))");
        sql.Should().Contain("ts DateTime TTL ts + INTERVAL 1 DAY");
    }

    [Fact]
    public void CreateTable_WithColumnComment()
    {
        var node = new CreateTableNode(
            Database: "db",
            Table: "t",
            Columns:
            [
                new ColumnDefNode("id", new ChUInt64(), Comment: "Primary key")
            ],
            Engine: new EngineClause("MergeTree", OrderBy: ["id"])
        );

        _renderer.Render(node).Should().Contain("id UInt64 COMMENT 'Primary key'");
    }

    [Fact]
    public void CreateTable_WithIndexes()
    {
        var node = new CreateTableNode(
            Database: "db",
            Table: "t",
            Columns: [new ColumnDefNode("id", new ChUInt64()), new ColumnDefNode("name", new ChString())],
            Engine: new EngineClause("MergeTree", OrderBy: ["id"]),
            Indexes: [new SkippingIndexDef("idx_name", "name", "set(100)", 4)]
        );

        _renderer.Render(node).Should().Contain("INDEX idx_name name TYPE set(100) GRANULARITY 4");
    }

    [Fact]
    public void CreateTable_WithProjections()
    {
        var node = new CreateTableNode(
            Database: "db",
            Table: "t",
            Columns: [new ColumnDefNode("id", new ChUInt64()), new ColumnDefNode("name", new ChString())],
            Engine: new EngineClause("MergeTree", OrderBy: ["id"]),
            Projections: [new ProjectionDef("proj_name", "SELECT name, count() GROUP BY name")]
        );

        _renderer.Render(node).Should().Contain("PROJECTION proj_name (SELECT name, count() GROUP BY name)");
    }

    [Fact]
    public void CreateTable_WithTableComment()
    {
        var node = new CreateTableNode(
            Database: "db",
            Table: "t",
            Columns: [new ColumnDefNode("id", new ChUInt64())],
            Engine: new EngineClause("MergeTree", OrderBy: ["id"]),
            Comment: "Test table"
        );

        _renderer.Render(node).Should().Contain("COMMENT 'Test table'");
    }

    [Fact]
    public void AlterTable_MultipleActions()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions:
            [
                new AddColumnAction(new ColumnDefNode("new_col", new ChString())),
                new DropColumnAction("old_col"),
                new ModifyColumnAction(new ColumnDefNode("existing", new ChUInt64()))
            ]
        );

        var sql = _renderer.Render(node);
        sql.Should().Contain("ALTER TABLE db.t");
        sql.Should().Contain("ADD COLUMN new_col String");
        sql.Should().Contain("DROP COLUMN old_col");
        sql.Should().Contain("MODIFY COLUMN existing UInt64");
    }

    [Fact]
    public void AlterTable_AddColumnAfter()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions: [new AddColumnAction(new ColumnDefNode("b", new ChString()), After: "a")]
        );

        _renderer.Render(node).Should().Contain("ADD COLUMN b String AFTER a");
    }

    [Fact]
    public void AlterTable_RenameColumn()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions: [new RenameColumnAction("old_name", "new_name")]
        );

        _renderer.Render(node).Should().Contain("RENAME COLUMN old_name TO new_name");
    }

    [Fact]
    public void AlterTable_ModifyOrderBy()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions: [new ModifyOrderByAction(["a", "b", "c"])]
        );

        _renderer.Render(node).Should().Contain("MODIFY ORDER BY (a, b, c)");
    }

    [Fact]
    public void AlterTable_ModifyTtl()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions: [new ModifyTtlAction([new TtlClause("ts + INTERVAL 30 DAY", "DELETE")])]
        );

        _renderer.Render(node).Should().Contain("MODIFY TTL ts + INTERVAL 30 DAY DELETE");
    }

    [Fact]
    public void AlterTable_AddIndex()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions: [new AddIndexAction(new SkippingIndexDef("idx", "col", "minmax", 3))]
        );

        _renderer.Render(node).Should().Contain("ADD INDEX idx col TYPE minmax GRANULARITY 3");
    }

    [Fact]
    public void AlterTable_DropIndex()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions: [new DropIndexAction("idx")]
        );

        _renderer.Render(node).Should().Contain("DROP INDEX idx");
    }

    [Fact]
    public void AlterTable_AddProjection()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions: [new AddProjectionAction(new ProjectionDef("proj", "SELECT a, count() GROUP BY a"))]
        );

        _renderer.Render(node).Should().Contain("ADD PROJECTION proj (SELECT a, count() GROUP BY a)");
    }

    [Fact]
    public void AlterTable_DropProjection()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions: [new DropProjectionAction("proj")]
        );

        _renderer.Render(node).Should().Contain("DROP PROJECTION proj");
    }

    [Fact]
    public void AlterTable_ModifySetting()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions: [new ModifySettingAction("index_granularity", "4096")]
        );

        _renderer.Render(node).Should().Contain("MODIFY SETTING index_granularity = 4096");
    }

    [Fact]
    public void AlterTable_ResetSetting()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions: [new ResetSettingAction("index_granularity")]
        );

        _renderer.Render(node).Should().Contain("RESET SETTING index_granularity");
    }

    [Fact]
    public void AlterTable_CommentColumn()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions: [new CommentColumnAction("col", "my comment")]
        );

        _renderer.Render(node).Should().Contain("COMMENT COLUMN col 'my comment'");
    }

    [Fact]
    public void AlterTable_OnCluster()
    {
        var node = new AlterTableNode(
            Database: "db",
            Table: "t",
            Actions: [new AddColumnAction(new ColumnDefNode("x", new ChString()))],
            OnCluster: "my_cluster"
        );

        _renderer.Render(node).Should().Contain("ON CLUSTER 'my_cluster'");
    }

    [Fact]
    public void DropTable_Basic()
    {
        var node = new DropTableNode("db", "t");
        _renderer.Render(node).Should().Be("DROP TABLE IF EXISTS db.t");
    }

    [Fact]
    public void DropTable_NoIfExists()
    {
        var node = new DropTableNode("db", "t", IfExists: false);
        _renderer.Render(node).Should().Be("DROP TABLE db.t");
    }

    [Fact]
    public void DropTable_OnCluster()
    {
        var node = new DropTableNode("db", "t", OnCluster: "cluster1");
        _renderer.Render(node).Should().Contain("ON CLUSTER 'cluster1'");
    }

    [Fact]
    public void RawSql_PassThrough()
    {
        var node = new RawSqlNode("SELECT 1");
        _renderer.Render(node).Should().Be("SELECT 1");
    }

    [Fact]
    public void Render_MultipleNodes_SemicolonSeparated()
    {
        var nodes = new SqlNode[]
        {
            new RawSqlNode("SELECT 1"),
            new RawSqlNode("SELECT 2")
        };

        _renderer.Render(nodes).Should().Be("SELECT 1;\n\nSELECT 2");
    }

    [Fact]
    public void CreateTable_ReservedWordColumn_GetsQuoted()
    {
        var node = new CreateTableNode(
            Database: "db",
            Table: "t",
            Columns: [new ColumnDefNode("key", new ChString()), new ColumnDefNode("index", new ChUInt64())],
            Engine: new EngineClause("MergeTree", OrderBy: ["`key`"])
        );

        var sql = _renderer.Render(node);
        sql.Should().Contain("`key` String");
        sql.Should().Contain("`index` UInt64");
    }

    // --- Materialized View tests ---

    [Fact]
    public void CreateMaterializedView_WithTargetTable()
    {
        var node = new CreateMaterializedViewNode(
            Database: "db",
            ViewName: "mv_events",
            SelectQuery: "SELECT toDate(ts) AS day, count() AS cnt FROM events GROUP BY day",
            TargetTable: "events_daily"
        );

        var sql = _renderer.Render(node);
        sql.Should().Contain("CREATE MATERIALIZED VIEW db.mv_events");
        sql.Should().Contain("TO events_daily");
        sql.Should().Contain("AS SELECT toDate(ts) AS day, count() AS cnt FROM events GROUP BY day");
    }

    [Fact]
    public void CreateMaterializedView_WithEngine()
    {
        var node = new CreateMaterializedViewNode(
            Database: "db",
            ViewName: "mv_events",
            SelectQuery: "SELECT toDate(ts) AS day, count() AS cnt FROM events GROUP BY day",
            Engine: new EngineClause("SummingMergeTree", OrderBy: ["day"])
        );

        var sql = _renderer.Render(node);
        sql.Should().Contain("CREATE MATERIALIZED VIEW db.mv_events");
        sql.Should().Contain("ENGINE = SummingMergeTree()");
        sql.Should().Contain("ORDER BY (day)");
        sql.Should().Contain("AS SELECT");
    }

    [Fact]
    public void CreateMaterializedView_WithOnCluster()
    {
        var node = new CreateMaterializedViewNode(
            Database: "db",
            ViewName: "mv_events",
            SelectQuery: "SELECT 1",
            TargetTable: "target",
            OnCluster: "prod_cluster"
        );

        _renderer.Render(node).Should().Contain("ON CLUSTER 'prod_cluster'");
    }

    [Fact]
    public void CreateMaterializedView_WithPopulate()
    {
        var node = new CreateMaterializedViewNode(
            Database: "db",
            ViewName: "mv_events",
            SelectQuery: "SELECT 1",
            Engine: new EngineClause("MergeTree", OrderBy: ["id"]),
            Populate: true
        );

        _renderer.Render(node).Should().Contain("POPULATE");
    }

    [Fact]
    public void CreateMaterializedView_IfNotExists()
    {
        var node = new CreateMaterializedViewNode(
            Database: "db",
            ViewName: "mv_events",
            SelectQuery: "SELECT 1",
            TargetTable: "target",
            IfNotExists: true
        );

        _renderer.Render(node).Should().Contain("CREATE MATERIALIZED VIEW IF NOT EXISTS db.mv_events");
    }

    [Fact]
    public void CreateMaterializedView_CommentBeforeAs()
    {
        var node = new CreateMaterializedViewNode(
            Database: "db",
            ViewName: "mv_events",
            SelectQuery: "SELECT 1",
            TargetTable: "target",
            Comment: "Daily aggregation"
        );

        var sql = _renderer.Render(node);
        var commentIdx = sql.IndexOf("COMMENT");
        var asIdx = sql.IndexOf("AS SELECT");
        commentIdx.Should().BeLessThan(asIdx, "COMMENT must appear before AS SELECT in ClickHouse syntax");
    }

    [Fact]
    public void DropMaterializedView_Basic()
    {
        var node = new DropMaterializedViewNode("db", "mv_events");
        _renderer.Render(node).Should().Be("DROP VIEW IF EXISTS db.mv_events");
    }

    [Fact]
    public void DropMaterializedView_WithOnCluster()
    {
        var node = new DropMaterializedViewNode("db", "mv_events", OnCluster: "cluster1");
        _renderer.Render(node).Should().Contain("ON CLUSTER 'cluster1'");
    }

    [Fact]
    public void AlterMaterializedViewQuery_Basic()
    {
        var node = new AlterMaterializedViewQueryNode(
            Database: "db",
            ViewName: "mv_events",
            NewSelectQuery: "SELECT toDate(ts) AS day, sum(amount) AS total FROM events GROUP BY day"
        );

        var sql = _renderer.Render(node);
        sql.Should().Contain("ALTER TABLE db.mv_events");
        sql.Should().Contain("MODIFY QUERY SELECT toDate(ts) AS day, sum(amount) AS total FROM events GROUP BY day");
    }

    [Fact]
    public void AlterMaterializedViewQuery_WithOnCluster()
    {
        var node = new AlterMaterializedViewQueryNode(
            Database: "db",
            ViewName: "mv_events",
            NewSelectQuery: "SELECT 1",
            OnCluster: "cluster1"
        );

        _renderer.Render(node).Should().Contain("ON CLUSTER 'cluster1'");
    }

    // --- Dictionary tests ---

    [Fact]
    public void CreateDictionary_Basic()
    {
        var node = new CreateDictionaryNode(
            Database: "db",
            DictionaryName: "country_codes",
            PrimaryKeys: ["id"],
            Attributes: [new DictionaryAttributeNode("name", "String")],
            SourceType: "CLICKHOUSE",
            SourceSettings: new Dictionary<string, string> { ["HOST"] = "localhost", ["PORT"] = "9000", ["DB"] = "db", ["TABLE"] = "countries" },
            LayoutType: "FLAT",
            LayoutParameters: null,
            LifetimeMin: 0,
            LifetimeMax: 300
        );

        var sql = _renderer.Render(node);
        sql.Should().Contain("CREATE DICTIONARY db.country_codes");
        sql.Should().Contain("name String");
        sql.Should().Contain("PRIMARY KEY id");
        sql.Should().Contain("SOURCE(CLICKHOUSE(");
        sql.Should().Contain("LAYOUT(FLAT())");
        sql.Should().Contain("LIFETIME(MIN 0 MAX 300)");
    }

    [Fact]
    public void CreateDictionary_OnCluster()
    {
        var node = new CreateDictionaryNode(
            Database: "db",
            DictionaryName: "dict1",
            PrimaryKeys: ["id"],
            Attributes: [new DictionaryAttributeNode("val", "UInt64")],
            SourceType: "CLICKHOUSE",
            SourceSettings: new Dictionary<string, string> { ["DB"] = "db", ["TABLE"] = "t" },
            LayoutType: "HASHED",
            LayoutParameters: null,
            LifetimeMin: 60,
            LifetimeMax: 120,
            OnCluster: "prod_cluster"
        );

        _renderer.Render(node).Should().Contain("ON CLUSTER 'prod_cluster'");
    }

    [Fact]
    public void CreateDictionary_IfNotExists()
    {
        var node = new CreateDictionaryNode(
            Database: "db",
            DictionaryName: "dict1",
            PrimaryKeys: ["id"],
            Attributes: [new DictionaryAttributeNode("val", "String")],
            SourceType: "CLICKHOUSE",
            SourceSettings: new Dictionary<string, string> { ["DB"] = "db", ["TABLE"] = "t" },
            LayoutType: "FLAT",
            LayoutParameters: null,
            LifetimeMin: 0,
            LifetimeMax: 300,
            IfNotExists: true
        );

        _renderer.Render(node).Should().Contain("CREATE DICTIONARY IF NOT EXISTS db.dict1");
    }

    [Fact]
    public void CreateDictionary_WithDefaults()
    {
        var node = new CreateDictionaryNode(
            Database: "db",
            DictionaryName: "dict1",
            PrimaryKeys: ["id"],
            Attributes: [new DictionaryAttributeNode("val", "String", DefaultExpression: "'unknown'")],
            SourceType: "CLICKHOUSE",
            SourceSettings: new Dictionary<string, string> { ["DB"] = "db", ["TABLE"] = "t" },
            LayoutType: "FLAT",
            LayoutParameters: null,
            LifetimeMin: 0,
            LifetimeMax: 300
        );

        _renderer.Render(node).Should().Contain("val String DEFAULT 'unknown'");
    }

    [Fact]
    public void CreateDictionary_OrReplace()
    {
        var node = new CreateDictionaryNode(
            Database: "db",
            DictionaryName: "dict1",
            PrimaryKeys: ["id"],
            Attributes: [new DictionaryAttributeNode("val", "String")],
            SourceType: "CLICKHOUSE",
            SourceSettings: new Dictionary<string, string> { ["DB"] = "db", ["TABLE"] = "t" },
            LayoutType: "FLAT",
            LayoutParameters: null,
            LifetimeMin: 0,
            LifetimeMax: 300,
            OrReplace: true
        );

        _renderer.Render(node).Should().Contain("CREATE OR REPLACE DICTIONARY db.dict1");
    }

    [Fact]
    public void CreateDictionary_CacheLayout()
    {
        var node = new CreateDictionaryNode(
            Database: "db",
            DictionaryName: "dict1",
            PrimaryKeys: ["id"],
            Attributes: [new DictionaryAttributeNode("val", "String")],
            SourceType: "CLICKHOUSE",
            SourceSettings: new Dictionary<string, string> { ["DB"] = "db", ["TABLE"] = "t" },
            LayoutType: "CACHE",
            LayoutParameters: new Dictionary<string, string> { ["SIZE_IN_CELLS"] = "10000" },
            LifetimeMin: 60,
            LifetimeMax: 300
        );

        _renderer.Render(node).Should().Contain("LAYOUT(CACHE(SIZE_IN_CELLS 10000))");
    }

    [Fact]
    public void DropDictionary_Basic()
    {
        var node = new DropDictionaryNode("db", "dict1");
        _renderer.Render(node).Should().Be("DROP DICTIONARY IF EXISTS db.dict1");
    }

    [Fact]
    public void DropDictionary_OnCluster()
    {
        var node = new DropDictionaryNode("db", "dict1", OnCluster: "cluster1");
        _renderer.Render(node).Should().Contain("ON CLUSTER 'cluster1'");
    }

    // --- Expression rendering tests ---

    [Fact]
    public void Render_Expression_ColumnRef()
    {
        var node = new ColumnRefNode("user_id");
        _renderer.RenderExpression(node).Should().Be("user_id");
    }

    [Fact]
    public void Render_Expression_ColumnRefWithTable()
    {
        var node = new ColumnRefNode("name", "users");
        _renderer.RenderExpression(node).Should().Be("users.name");
    }

    [Fact]
    public void Render_Expression_Star()
    {
        var node = new StarNode();
        _renderer.RenderExpression(node).Should().Be("*");
    }

    [Fact]
    public void Render_Expression_LiteralString()
    {
        var node = new LiteralNode("hello", LiteralType.String);
        _renderer.RenderExpression(node).Should().Be("'hello'");
    }

    [Fact]
    public void Render_Expression_LiteralInt()
    {
        var node = new LiteralNode(42, LiteralType.Integer);
        _renderer.RenderExpression(node).Should().Be("42");
    }

    [Fact]
    public void Render_Expression_LiteralNull()
    {
        var node = new LiteralNode(null, LiteralType.Null);
        _renderer.RenderExpression(node).Should().Be("NULL");
    }

    [Fact]
    public void Render_Expression_LiteralBoolTrue()
    {
        var node = new LiteralNode(true, LiteralType.Boolean);
        _renderer.RenderExpression(node).Should().Be("1");
    }

    [Fact]
    public void Render_Expression_LiteralBoolFalse()
    {
        var node = new LiteralNode(false, LiteralType.Boolean);
        _renderer.RenderExpression(node).Should().Be("0");
    }

    [Fact]
    public void Render_Expression_FunctionCall()
    {
        var node = new FunctionCallNode("count", []);
        _renderer.RenderExpression(node).Should().Be("count()");
    }

    [Fact]
    public void Render_Expression_FunctionCallDistinct()
    {
        var node = new FunctionCallNode("count", [new ColumnRefNode("user_id")], Distinct: true);
        _renderer.RenderExpression(node).Should().Be("count(DISTINCT user_id)");
    }

    [Fact]
    public void Render_Expression_BinaryOp()
    {
        var left = new ColumnRefNode("user_id");
        var right = new LiteralNode(1, LiteralType.Integer);
        var node = new BinaryOpNode(left, "=", right);
        _renderer.RenderExpression(node).Should().Be("(user_id = 1)");
    }

    [Fact]
    public void Render_Expression_InList()
    {
        var col = new ColumnRefNode("status");
        var values = new InListSource([
            new LiteralNode(1, LiteralType.Integer),
            new LiteralNode(2, LiteralType.Integer),
            new LiteralNode(3, LiteralType.Integer)
        ]);
        var node = new InNode(col, values);
        _renderer.RenderExpression(node).Should().Be("status IN (1, 2, 3)");
    }

    [Fact]
    public void Render_Expression_NotIn()
    {
        var col = new ColumnRefNode("status");
        var values = new InListSource([new LiteralNode(1, LiteralType.Integer)]);
        var node = new InNode(col, values, Not: true);
        _renderer.RenderExpression(node).Should().Be("status NOT IN (1)");
    }

    [Fact]
    public void Render_Expression_GlobalIn()
    {
        var col = new ColumnRefNode("user_id");
        var subquery = new InSubquerySource(new SelectQueryNode(
            Columns: [new SelectExpressionNode(new ColumnRefNode("user_id"))],
            From: new FromClauseNode(new TableRefNode(null, "blocked_users"))
        ));
        var node = new InNode(col, subquery, Global: true);
        _renderer.RenderExpression(node).Should().Be("user_id GLOBAL IN (SELECT user_id\nFROM blocked_users)");
    }

    [Fact]
    public void Render_Expression_Between()
    {
        var expr = new ColumnRefNode("age");
        var low = new LiteralNode(18, LiteralType.Integer);
        var high = new LiteralNode(65, LiteralType.Integer);
        var node = new BetweenNode(expr, low, high);
        _renderer.RenderExpression(node).Should().Be("age BETWEEN 18 AND 65");
    }

    [Fact]
    public void Render_Expression_Case()
    {
        var whenClauses = new List<WhenClauseNode>
        {
            new(new BinaryOpNode(new ColumnRefNode("age"), "<", new LiteralNode(18, LiteralType.Integer)),
                new LiteralNode("minor", LiteralType.String))
        };
        var elseExpr = new LiteralNode("adult", LiteralType.String);
        var node = new CaseNode(whenClauses, elseExpr);
        var result = _renderer.RenderExpression(node);
        result.Should().Contain("CASE");
        result.Should().Contain("WHEN");
        result.Should().Contain("THEN");
        result.Should().Contain("ELSE");
        result.Should().Contain("END");
    }

    [Fact]
    public void Render_Expression_Cast()
    {
        var expr = new ColumnRefNode("value");
        var node = new CastNode(expr, "UInt64");
        _renderer.RenderExpression(node).Should().Be("CAST(value AS UInt64)");
    }

    [Fact]
    public void Render_Expression_Raw()
    {
        var node = new RawExpressionNode("custom_func(1, 2, 3)");
        _renderer.RenderExpression(node).Should().Be("custom_func(1, 2, 3)");
    }

    [Fact]
    public void Render_Expression_Tuple()
    {
        var elements = new List<ExpressionNode>
        {
            new ColumnRefNode("a"),
            new ColumnRefNode("b"),
            new ColumnRefNode("c")
        };
        var node = new TupleNode(elements);
        _renderer.RenderExpression(node).Should().Be("(a, b, c)");
    }

    [Fact]
    public void Render_Expression_Array()
    {
        var elements = new List<ExpressionNode>
        {
            new LiteralNode(1, LiteralType.Integer),
            new LiteralNode(2, LiteralType.Integer),
            new LiteralNode(3, LiteralType.Integer)
        };
        var node = new ArrayNode(elements);
        _renderer.RenderExpression(node).Should().Be("[1, 2, 3]");
    }

    [Fact]
    public void Render_Expression_Lambda()
    {
        var params_ = new List<string> { "x" };
        var body = new BinaryOpNode(new ColumnRefNode("x"), "+", new LiteralNode(1, LiteralType.Integer));
        var node = new LambdaNode(params_, body);
        _renderer.RenderExpression(node).Should().Be("x -> (x + 1)");
    }

    // --- SELECT Query rendering tests ---

    [Fact]
    public void Render_SelectQuery_Simple()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events"))
        );
        _renderer.Render(node).Should().Be("SELECT *\nFROM events");
    }

    [Fact]
    public void Render_SelectQuery_WithColumns()
    {
        var node = new SelectQueryNode(
            Columns: [
                new SelectExpressionNode(new ColumnRefNode("user_id")),
                new SelectExpressionNode(new ColumnRefNode("event_name"))
            ],
            From: new FromClauseNode(new TableRefNode(null, "events"))
        );
        _renderer.Render(node).Should().Be("SELECT user_id, event_name\nFROM events");
    }

    [Fact]
    public void Render_SelectQuery_WithAlias()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new ColumnRefNode("user_id"), Alias: "uid")],
            From: new FromClauseNode(new TableRefNode(null, "events"))
        );
        _renderer.Render(node).Should().Be("SELECT user_id AS uid\nFROM events");
    }

    [Fact]
    public void Render_SelectQuery_Where()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            Where: new BinaryOpNode(new ColumnRefNode("user_id"), "=", new LiteralNode(1, LiteralType.Integer))
        );
        var sql = _renderer.Render(node);
        sql.Should().Contain("SELECT *");
        sql.Should().Contain("FROM events");
        sql.Should().Contain("WHERE (user_id = 1)");
    }

    [Fact]
    public void Render_SelectQuery_Prewhere()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            Prewhere: new BinaryOpNode(new ColumnRefNode("event_type"), "=", new LiteralNode("click", LiteralType.String))
        );
        var sql = _renderer.Render(node);
        sql.Should().Contain("PREWHERE (event_type = 'click')");
    }

    [Fact]
    public void Render_SelectQuery_PrewhereAndWhere()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            Prewhere: new BinaryOpNode(new ColumnRefNode("event_type"), "=", new LiteralNode("click", LiteralType.String)),
            Where: new BinaryOpNode(new ColumnRefNode("user_id"), ">", new LiteralNode(100, LiteralType.Integer))
        );
        var sql = _renderer.Render(node);
        var prewhereIdx = sql.IndexOf("PREWHERE");
        var whereIdx = sql.IndexOf("WHERE");
        prewhereIdx.Should().BeLessThan(whereIdx, "PREWHERE must appear before WHERE");
    }

    [Fact]
    public void Render_SelectQuery_FinalOnFrom()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events"), Final: true)
        );
        _renderer.Render(node).Should().Contain("FROM events FINAL");
    }

    [Fact]
    public void Render_SelectQuery_SampleOnFrom()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events"), Sample: new SampleClauseNode(new LiteralNode(0.1, LiteralType.Float)))
        );
        _renderer.Render(node).Should().Contain("FROM events SAMPLE 0.1");
    }

    [Fact]
    public void Render_SelectQuery_FinalAndSample()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events"), Final: true, Sample: new SampleClauseNode(new LiteralNode(0.1, LiteralType.Float)))
        );
        _renderer.Render(node).Should().Contain("FROM events FINAL SAMPLE 0.1");
    }

    [Fact]
    public void Render_SelectQuery_SampleWithOffset()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events"), Sample: new SampleClauseNode(
                new LiteralNode(0.1, LiteralType.Float),
                Offset: new LiteralNode(0.5, LiteralType.Float)))
        );
        _renderer.Render(node).Should().Contain("FROM events SAMPLE 0.1 OFFSET 0.5");
    }

    [Fact]
    public void Render_SelectQuery_ArrayJoin()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            ArrayJoin: new ArrayJoinClauseNode([new ColumnRefNode("tags")], Left: false)
        );
        _renderer.Render(node).Should().Contain("ARRAY JOIN tags");
    }

    [Fact]
    public void Render_SelectQuery_LeftArrayJoin()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            ArrayJoin: new ArrayJoinClauseNode([new ColumnRefNode("tags")], Left: true)
        );
        _renderer.Render(node).Should().Contain("LEFT ARRAY JOIN tags");
    }

    [Fact]
    public void Render_SelectQuery_InnerJoin()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            Joins: [new JoinClauseNode(
                Type: JoinType.Inner,
                Source: new TableRefNode(null, "users"),
                On: new BinaryOpNode(new ColumnRefNode("user_id", "events"), "=", new ColumnRefNode("id", "users"))
            )]
        );
        var sql = _renderer.Render(node);
        sql.Should().Contain("INNER JOIN users");
        sql.Should().Contain("ON");
    }

    [Fact]
    public void Render_SelectQuery_AnyLeftJoin()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            Joins: [new JoinClauseNode(
                Type: JoinType.AnyLeft,
                Source: new TableRefNode(null, "users"),
                On: new BinaryOpNode(new ColumnRefNode("user_id"), "=", new ColumnRefNode("id"))
            )]
        );
        _renderer.Render(node).Should().Contain("ANY LEFT JOIN users");
    }

    [Fact]
    public void Render_SelectQuery_GlobalLeftJoin()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            Joins: [new JoinClauseNode(
                Type: JoinType.Left,
                Source: new TableRefNode(null, "users"),
                On: new BinaryOpNode(new ColumnRefNode("user_id"), "=", new ColumnRefNode("id")),
                Global: true
            )]
        );
        _renderer.Render(node).Should().Contain("GLOBAL LEFT JOIN users");
    }

    [Fact]
    public void Render_SelectQuery_JoinWithUsing()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            Joins: [new JoinClauseNode(
                Type: JoinType.Inner,
                Source: new TableRefNode(null, "users"),
                Using: ["user_id"]
            )]
        );
        _renderer.Render(node).Should().Contain("INNER JOIN users USING (user_id)");
    }

    [Fact]
    public void Render_SelectQuery_GroupBy()
    {
        var node = new SelectQueryNode(
            Columns: [
                new SelectExpressionNode(new ColumnRefNode("user_id")),
                new SelectExpressionNode(new FunctionCallNode("count", []))
            ],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            GroupBy: [new ColumnRefNode("user_id")]
        );
        _renderer.Render(node).Should().Contain("GROUP BY user_id");
    }

    [Fact]
    public void Render_SelectQuery_GroupByWithTotals()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new ColumnRefNode("user_id"))],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            GroupBy: [new ColumnRefNode("user_id")],
            GroupByModifier: GroupByModifier.WithTotals
        );
        _renderer.Render(node).Should().Contain("GROUP BY user_id WITH TOTALS");
    }

    [Fact]
    public void Render_SelectQuery_GroupByWithRollup()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new ColumnRefNode("user_id"))],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            GroupBy: [new ColumnRefNode("user_id")],
            GroupByModifier: GroupByModifier.WithRollup
        );
        _renderer.Render(node).Should().Contain("GROUP BY user_id WITH ROLLUP");
    }

    [Fact]
    public void Render_SelectQuery_OrderBy()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            OrderBy: [new OrderByItemNode(new ColumnRefNode("created_at"), Direction: SortDirection.Desc)]
        );
        _renderer.Render(node).Should().Contain("ORDER BY created_at DESC");
    }

    [Fact]
    public void Render_SelectQuery_OrderByWithFill()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            OrderBy: [new OrderByItemNode(
                new ColumnRefNode("dt"),
                Direction: SortDirection.Asc,
                WithFill: new WithFillNode(
                    From: new LiteralNode("2024-01-01", LiteralType.String),
                    To: new LiteralNode("2024-12-31", LiteralType.String),
                    Step: new LiteralNode(1, LiteralType.Integer)
                )
            )]
        );
        var sql = _renderer.Render(node);
        sql.Should().Contain("ORDER BY dt ASC");
        sql.Should().Contain("WITH FILL");
        sql.Should().Contain("FROM '2024-01-01'");
        sql.Should().Contain("TO '2024-12-31'");
        sql.Should().Contain("STEP 1");
    }

    [Fact]
    public void Render_SelectQuery_Limit()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            Limit: new LimitClauseNode(new LiteralNode(100, LiteralType.Integer))
        );
        _renderer.Render(node).Should().Contain("LIMIT 100");
    }

    [Fact]
    public void Render_SelectQuery_LimitOffset()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            Limit: new LimitClauseNode(new LiteralNode(100, LiteralType.Integer), Offset: new LiteralNode(50, LiteralType.Integer))
        );
        _renderer.Render(node).Should().Contain("LIMIT 100 OFFSET 50");
    }

    [Fact]
    public void Render_SelectQuery_LimitBy()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            LimitBy: new LimitByClauseNode(new LiteralNode(5, LiteralType.Integer), [new ColumnRefNode("user_id")])
        );
        _renderer.Render(node).Should().Contain("LIMIT 5 BY user_id");
    }

    [Fact]
    public void Render_SelectQuery_Settings()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            Settings: [new SettingNode("max_threads", "4")]
        );
        _renderer.Render(node).Should().Contain("SETTINGS max_threads = 4");
    }

    [Fact]
    public void Render_SelectQuery_Distinct()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new ColumnRefNode("user_id"))],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            Distinct: true
        );
        _renderer.Render(node).Should().Contain("SELECT DISTINCT user_id");
    }

    [Fact]
    public void Render_SelectQuery_DistinctOn()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new ColumnRefNode("user_id"))],
            From: new FromClauseNode(new TableRefNode(null, "events")),
            Distinct: true,
            DistinctOn: [new ColumnRefNode("user_id")]
        );
        _renderer.Render(node).Should().Contain("SELECT DISTINCT ON (user_id)");
    }

    [Fact]
    public void Render_SelectQuery_Subquery()
    {
        var subquery = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new ColumnRefNode("user_id"))],
            From: new FromClauseNode(new TableRefNode(null, "events"))
        );
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new SubqueryNode(subquery, Alias: "sub"))
        );
        var sql = _renderer.Render(node);
        sql.Should().Contain("FROM (");
        sql.Should().Contain("SELECT user_id");
        sql.Should().Contain("FROM events");
        sql.Should().Contain(") AS sub");
    }

    [Fact]
    public void Render_SelectQuery_TableFunction()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableFunctionNode("remote", [
                new LiteralNode("host", LiteralType.String),
                new LiteralNode("db", LiteralType.String),
                new LiteralNode("tbl", LiteralType.String)
            ]))
        );
        _renderer.Render(node).Should().Contain("FROM remote('host', 'db', 'tbl')");
    }

    [Fact]
    public void Render_SelectQuery_Cte()
    {
        var cteQuery = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new ColumnRefNode("user_id"))],
            From: new FromClauseNode(new TableRefNode(null, "events"))
        );
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode(null, "cte")),
            Ctes: [new CteNode("cte", cteQuery)]
        );
        var sql = _renderer.Render(node);
        sql.Should().Contain("WITH cte AS");
        sql.Should().Contain("SELECT user_id");
        sql.Should().Contain("FROM events");
        sql.Should().Contain("SELECT *");
        sql.Should().Contain("FROM cte");
    }

    [Fact]
    public void Render_SelectQuery_AllClauses_CorrectOrder()
    {
        var node = new SelectQueryNode(
            Ctes: [new CteNode("recent", new SelectQueryNode(
                Columns: [new SelectExpressionNode(new StarNode())],
                From: new FromClauseNode(new TableRefNode(null, "events")),
                Where: new BinaryOpNode(new ColumnRefNode("created_at"), ">", new RawExpressionNode("now() - INTERVAL 1 DAY"))
            ))],
            Columns: [
                new SelectExpressionNode(new ColumnRefNode("user_id")),
                new SelectExpressionNode(new FunctionCallNode("count", []), Alias: "cnt")
            ],
            Distinct: false,
            From: new FromClauseNode(new TableRefNode(null, "recent"), Final: true),
            Prewhere: new BinaryOpNode(new ColumnRefNode("event_type"), "=", new LiteralNode("click", LiteralType.String)),
            Where: new BinaryOpNode(new ColumnRefNode("user_id"), ">", new LiteralNode(0, LiteralType.Integer)),
            GroupBy: [new ColumnRefNode("user_id")],
            GroupByModifier: GroupByModifier.WithTotals,
            OrderBy: [new OrderByItemNode(new ColumnRefNode("cnt"), Direction: SortDirection.Desc)],
            Limit: new LimitClauseNode(new LiteralNode(10, LiteralType.Integer)),
            Settings: [new SettingNode("max_threads", "8")]
        );

        var sql = _renderer.Render(node);

        // Verify clause order (search from the outer SELECT, skipping CTE content)
        var outerSelectIdx = sql.IndexOf("SELECT user_id");
        var fromIdx = sql.IndexOf("FROM recent", outerSelectIdx);
        var prewhereIdx = sql.IndexOf("PREWHERE", fromIdx);
        var whereIdx = sql.IndexOf("WHERE", prewhereIdx + 1);
        var groupIdx = sql.IndexOf("GROUP BY", whereIdx);
        var orderIdx = sql.IndexOf("ORDER BY", groupIdx);
        var limitIdx = sql.IndexOf("LIMIT", orderIdx);
        var settingsIdx = sql.IndexOf("SETTINGS", limitIdx);

        outerSelectIdx.Should().BeGreaterThan(0, "outer SELECT should come after WITH");
        fromIdx.Should().BeGreaterThan(outerSelectIdx);
        prewhereIdx.Should().BeGreaterThan(fromIdx);
        whereIdx.Should().BeGreaterThan(prewhereIdx);
        groupIdx.Should().BeGreaterThan(whereIdx);
        orderIdx.Should().BeGreaterThan(groupIdx);
        limitIdx.Should().BeGreaterThan(orderIdx);
        settingsIdx.Should().BeGreaterThan(limitIdx);

        // Verify key content
        sql.Should().Contain("WITH recent AS");
        sql.Should().Contain("FROM recent FINAL");
        sql.Should().Contain("WITH TOTALS");
        sql.Should().Contain("ORDER BY cnt DESC");
    }
}
