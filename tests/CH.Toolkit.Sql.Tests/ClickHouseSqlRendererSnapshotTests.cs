using CH.Toolkit.Sql;
using CH.Toolkit.Types;

namespace CH.Toolkit.Sql.Tests;

public class ClickHouseSqlRendererSnapshotTests
{
    private readonly ClickHouseSqlRenderer _renderer = new();

    [Fact]
    public Task FullFeaturedCreateTable()
    {
        var node = new CreateTableNode(
            Database: "analytics",
            Table: "events",
            IfNotExists: true,
            OnCluster: "main_cluster",
            Columns:
            [
                new ColumnDefNode("id", new ChUInt64()),
                new ColumnDefNode("event_type", new ChLowCardinality(new ChString())),
                new ColumnDefNode("user_id", new ChUInt32()),
                new ColumnDefNode("payload", new ChString(), Codec: "ZSTD(3)"),
                new ColumnDefNode("created_at", new ChDateTime("UTC"),
                    Default: new ColumnDefault(ColumnDefaultKind.Default, "now()"),
                    Comment: "Event timestamp"),
                new ColumnDefNode("metadata", new ChMap(new ChString(), new ChString())),
                new ColumnDefNode("tags", new ChArray(new ChString())),
                new ColumnDefNode("computed_value", new ChFloat64(),
                    Default: new ColumnDefault(ColumnDefaultKind.Materialized, "length(payload)")),
                new ColumnDefNode("expired_at", new ChDateTime(),
                    TtlExpression: "created_at + INTERVAL 90 DAY")
            ],
            Engine: new EngineClause(
                EngineName: "MergeTree",
                OrderBy: ["event_type", "created_at", "id"],
                PartitionBy: ["toYYYYMM(created_at)"],
                PrimaryKey: "event_type, created_at",
                SampleBy: "id",
                Ttl: [new TtlClause("created_at + INTERVAL 365 DAY", "DELETE")],
                Settings: ["index_granularity = 8192", "min_bytes_for_wide_part = 0"]),
            Indexes:
            [
                new SkippingIndexDef("idx_user", "user_id", "minmax", 4),
                new SkippingIndexDef("idx_payload", "payload", "tokenbf_v1(10240, 3, 0)", 2)
            ],
            Projections:
            [
                new ProjectionDef("proj_by_user", "SELECT user_id, count() GROUP BY user_id")
            ],
            Comment: "Main event tracking table");

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task MinimalMergeTreeCreateTable()
    {
        var node = new CreateTableNode(
            Database: "default",
            Table: "simple",
            Columns:
            [
                new ColumnDefNode("id", new ChUInt64()),
                new ColumnDefNode("name", new ChString())
            ],
            Engine: new EngineClause(
                EngineName: "MergeTree",
                OrderBy: ["id"]));

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task MultiActionAlterTable()
    {
        var node = new AlterTableNode(
            Database: "analytics",
            Table: "events",
            OnCluster: "main_cluster",
            Actions:
            [
                new AddColumnAction(
                    new ColumnDefNode("region", new ChLowCardinality(new ChString())),
                    After: "user_id"),
                new AddColumnAction(
                    new ColumnDefNode("score", new ChFloat32(),
                        Default: new ColumnDefault(ColumnDefaultKind.Default, "0.0"))),
                new DropColumnAction("metadata"),
                new ModifyColumnAction(
                    new ColumnDefNode("payload", new ChString(), Codec: "LZ4HC(9)")),
                new RenameColumnAction("tags", "labels"),
                new AddIndexAction(new SkippingIndexDef("idx_region", "region", "set(100)", 2)),
                new DropIndexAction("idx_payload"),
                new ModifySettingAction("index_granularity", "4096"),
                new CommentColumnAction("score", "Relevance score"),
                new CommentTableAction("Updated event table with regions")
            ]);

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task CreateMaterializedView()
    {
        var node = new CreateMaterializedViewNode(
            Database: "analytics",
            ViewName: "hourly_events",
            IfNotExists: true,
            OnCluster: "main_cluster",
            TargetTable: "analytics.hourly_events_dest",
            SelectQuery: "SELECT toStartOfHour(created_at) AS hour, event_type, count() AS cnt FROM analytics.events GROUP BY hour, event_type",
            Comment: "Hourly aggregation of events");

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task CreateMaterializedViewWithEngine()
    {
        var node = new CreateMaterializedViewNode(
            Database: "analytics",
            ViewName: "daily_stats",
            IfNotExists: true,
            Engine: new EngineClause(
                EngineName: "SummingMergeTree",
                OrderBy: ["date", "event_type"]),
            Columns:
            [
                new ColumnDefNode("date", new ChDate()),
                new ColumnDefNode("event_type", new ChLowCardinality(new ChString())),
                new ColumnDefNode("cnt", new ChUInt64())
            ],
            SelectQuery: "SELECT toDate(created_at) AS date, event_type, count() AS cnt FROM analytics.events GROUP BY date, event_type");

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task DropMaterializedView()
    {
        var node = new DropMaterializedViewNode(
            Database: "analytics",
            ViewName: "hourly_events",
            IfExists: true,
            OnCluster: "main_cluster");

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task CreateDictionaryWithCacheLayout()
    {
        var node = new CreateDictionaryNode(
            Database: "analytics",
            DictionaryName: "user_names",
            PrimaryKeys: ["user_id"],
            Attributes:
            [
                new DictionaryAttributeNode("name", "String", DefaultExpression: "'unknown'"),
                new DictionaryAttributeNode("email", "String"),
                new DictionaryAttributeNode("tier", "String", IsInjective: true)
            ],
            SourceType: "clickhouse",
            SourceSettings: new Dictionary<string, string>
            {
                ["host"] = "localhost",
                ["port"] = "9000",
                ["db"] = "analytics",
                ["table"] = "users"
            },
            LayoutType: "cache",
            LayoutParameters: new Dictionary<string, string> { ["SIZE_IN_CELLS"] = "100000" },
            LifetimeMin: 300,
            LifetimeMax: 600,
            IfNotExists: true,
            Comment: "User lookup dictionary");

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task DropDictionary()
    {
        var node = new DropDictionaryNode(
            Database: "analytics",
            DictionaryName: "user_names",
            IfExists: true,
            OnCluster: "main_cluster");

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task ComplexSelectWithJoinsAndCtes()
    {
        var cte = new CteNode("active_users", new SelectQueryNode(
            Columns: [new SelectExpressionNode(new ColumnRefNode("user_id"))],
            From: new FromClauseNode(new TableRefNode("analytics", "users")),
            Where: new BinaryOpNode(
                new ColumnRefNode("status"),
                "=",
                new LiteralNode("active", LiteralType.String))));

        var node = new SelectQueryNode(
            Ctes: [cte],
            Columns:
            [
                new SelectExpressionNode(new ColumnRefNode("event_type", "e")),
                new SelectExpressionNode(
                    new FunctionCallNode("count", []),
                    Alias: "event_count"),
                new SelectExpressionNode(
                    new FunctionCallNode("uniqExact", [new ColumnRefNode("user_id", "e")]),
                    Alias: "unique_users")
            ],
            From: new FromClauseNode(
                new TableRefNode("analytics", "events", Alias: "e"),
                Final: true),
            Joins:
            [
                new JoinClauseNode(
                    JoinType.Inner,
                    new TableRefNode(null, "active_users", Alias: "au"),
                    On: new BinaryOpNode(
                        new ColumnRefNode("user_id", "e"),
                        "=",
                        new ColumnRefNode("user_id", "au")))
            ],
            Where: new BinaryOpNode(
                new ColumnRefNode("created_at", "e"),
                ">=",
                new RawExpressionNode("now() - INTERVAL 7 DAY")),
            GroupBy: [new ColumnRefNode("event_type", "e")],
            GroupByModifier: GroupByModifier.WithTotals,
            Having: new BinaryOpNode(
                new FunctionCallNode("count", []),
                ">",
                new LiteralNode(100, LiteralType.Integer)),
            OrderBy:
            [
                new OrderByItemNode(
                    new ColumnRefNode("event_count"),
                    SortDirection.Desc,
                    NullsPosition.Last)
            ],
            Limit: new LimitClauseNode(
                new LiteralNode(50, LiteralType.Integer),
                new LiteralNode(0, LiteralType.Integer)));

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task SelectWithWindowFunction()
    {
        var node = new SelectQueryNode(
            Columns:
            [
                new SelectExpressionNode(new ColumnRefNode("user_id")),
                new SelectExpressionNode(new ColumnRefNode("event_type")),
                new SelectExpressionNode(new ColumnRefNode("created_at")),
                new SelectExpressionNode(
                    new WindowFunctionNode(
                        new FunctionCallNode("row_number", []),
                        new WindowSpecNode(
                            PartitionBy: [new ColumnRefNode("user_id")],
                            OrderBy: [new OrderByItemNode(new ColumnRefNode("created_at"), SortDirection.Desc)],
                            Frame: new WindowFrameNode(
                                WindowFrameType.Rows,
                                new WindowFrameBound(WindowFrameBoundKind.UnboundedPreceding),
                                new WindowFrameBound(WindowFrameBoundKind.CurrentRow)))),
                    Alias: "row_num"),
                new SelectExpressionNode(
                    new WindowFunctionNode(
                        new FunctionCallNode("sum", [new ColumnRefNode("amount")]),
                        new WindowSpecNode(
                            PartitionBy: [new ColumnRefNode("user_id")],
                            OrderBy: [new OrderByItemNode(new ColumnRefNode("created_at"))],
                            Frame: new WindowFrameNode(
                                WindowFrameType.Range,
                                new WindowFrameBound(WindowFrameBoundKind.UnboundedPreceding),
                                new WindowFrameBound(WindowFrameBoundKind.CurrentRow)))),
                    Alias: "running_total")
            ],
            From: new FromClauseNode(new TableRefNode("analytics", "transactions")));

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task UnionAllSetOperation()
    {
        var first = new SelectQueryNode(
            Columns:
            [
                new SelectExpressionNode(new ColumnRefNode("id")),
                new SelectExpressionNode(new ColumnRefNode("name")),
                new SelectExpressionNode(
                    new LiteralNode("active", LiteralType.String),
                    Alias: "source")
            ],
            From: new FromClauseNode(new TableRefNode("default", "active_users")));

        var second = new SelectQueryNode(
            Columns:
            [
                new SelectExpressionNode(new ColumnRefNode("id")),
                new SelectExpressionNode(new ColumnRefNode("name")),
                new SelectExpressionNode(
                    new LiteralNode("archived", LiteralType.String),
                    Alias: "source")
            ],
            From: new FromClauseNode(new TableRefNode("default", "archived_users")));

        var node = new SetOperationQueryNode(first, [new SetOperationClause(SetOperationKind.UnionAll, second)]);

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task DropTableWithCluster()
    {
        var node = new DropTableNode(
            Database: "analytics",
            Table: "old_events",
            IfExists: true,
            OnCluster: "main_cluster");

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task SelectWithSubqueryAndIn()
    {
        var subquery = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new ColumnRefNode("user_id"))],
            From: new FromClauseNode(new TableRefNode("analytics", "banned_users")));

        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode("analytics", "events")),
            Where: new InNode(
                new ColumnRefNode("user_id"),
                new InSubquerySource(subquery),
                Not: true));

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task SelectWithCaseExpression()
    {
        var node = new SelectQueryNode(
            Columns:
            [
                new SelectExpressionNode(new ColumnRefNode("user_id")),
                new SelectExpressionNode(
                    new CaseNode(
                        WhenClauses:
                        [
                            new WhenClauseNode(
                                new BinaryOpNode(new ColumnRefNode("score"), ">=", new LiteralNode(90, LiteralType.Integer)),
                                new LiteralNode("A", LiteralType.String)),
                            new WhenClauseNode(
                                new BinaryOpNode(new ColumnRefNode("score"), ">=", new LiteralNode(70, LiteralType.Integer)),
                                new LiteralNode("B", LiteralType.String)),
                            new WhenClauseNode(
                                new BinaryOpNode(new ColumnRefNode("score"), ">=", new LiteralNode(50, LiteralType.Integer)),
                                new LiteralNode("C", LiteralType.String))
                        ],
                        Else: new LiteralNode("F", LiteralType.String)),
                    Alias: "grade")
            ],
            From: new FromClauseNode(new TableRefNode("default", "students")));

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task SelectWithPrewhereAndArrayJoin()
    {
        var node = new SelectQueryNode(
            Columns:
            [
                new SelectExpressionNode(new ColumnRefNode("id")),
                new SelectExpressionNode(new ColumnRefNode("tag"))
            ],
            From: new FromClauseNode(new TableRefNode("analytics", "events")),
            ArrayJoin: new ArrayJoinClauseNode(
                [new ColumnRefNode("tags")],
                Left: true),
            Prewhere: new BinaryOpNode(
                new ColumnRefNode("created_at"),
                ">",
                new RawExpressionNode("'2024-01-01'")),
            Where: new BinaryOpNode(
                new ColumnRefNode("event_type"),
                "=",
                new LiteralNode("click", LiteralType.String)));

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task InsertSelectStatement()
    {
        var selectNode = new SelectQueryNode(
            Columns:
            [
                new SelectExpressionNode(new ColumnRefNode("id")),
                new SelectExpressionNode(new ColumnRefNode("name")),
                new SelectExpressionNode(
                    new FunctionCallNode("now", []),
                    Alias: "imported_at")
            ],
            From: new FromClauseNode(new TableRefNode("staging", "users")),
            Where: new BinaryOpNode(
                new ColumnRefNode("active"),
                "=",
                new LiteralNode(1, LiteralType.Integer)));

        var node = new InsertSelectNode(
            Database: "production",
            Table: "users",
            Columns: ["id", "name", "imported_at"],
            Query: selectNode);

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task AlterMaterializedViewQuery()
    {
        var node = new AlterMaterializedViewQueryNode(
            Database: "analytics",
            ViewName: "hourly_events",
            NewSelectQuery: "SELECT toStartOfHour(created_at) AS hour, event_type, count() AS cnt, uniq(user_id) AS users FROM analytics.events GROUP BY hour, event_type",
            OnCluster: "main_cluster");

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task MultipleStatementsRendered()
    {
        var nodes = new SqlNode[]
        {
            new CreateTableNode(
                Database: "default",
                Table: "logs",
                Columns: [new ColumnDefNode("message", new ChString())],
                Engine: new EngineClause("MergeTree", OrderBy: ["tuple()"])),
            new AlterTableNode(
                Database: "default",
                Table: "logs",
                Actions: [new AddColumnAction(new ColumnDefNode("level", new ChUInt8()))]),
            new DropTableNode("default", "old_logs")
        };

        return Verifier.Verify(_renderer.Render(nodes));
    }

    [Fact]
    public Task ReplacingMergeTreeWithVersion()
    {
        var node = new CreateTableNode(
            Database: "default",
            Table: "deduped",
            Columns:
            [
                new ColumnDefNode("id", new ChUInt64()),
                new ColumnDefNode("data", new ChString()),
                new ColumnDefNode("version", new ChUInt32())
            ],
            Engine: new EngineClause(
                EngineName: "ReplacingMergeTree",
                EngineArgs: ["version"],
                OrderBy: ["id"]));

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task SelectWithGlobalJoinAndUsing()
    {
        var node = new SelectQueryNode(
            Columns:
            [
                new SelectExpressionNode(new ColumnRefNode("id", "e")),
                new SelectExpressionNode(new ColumnRefNode("name", "u"))
            ],
            From: new FromClauseNode(
                new TableRefNode("analytics", "events", Alias: "e")),
            Joins:
            [
                new JoinClauseNode(
                    JoinType.Left,
                    new TableRefNode("analytics", "users", Alias: "u"),
                    Using: ["user_id"],
                    Global: true)
            ]);

        return Verifier.Verify(_renderer.Render(node));
    }

    [Fact]
    public Task SelectWithLimitByAndSettings()
    {
        var node = new SelectQueryNode(
            Columns: [new SelectExpressionNode(new StarNode())],
            From: new FromClauseNode(new TableRefNode("default", "events")),
            OrderBy: [new OrderByItemNode(new ColumnRefNode("created_at"), SortDirection.Desc)],
            Limit: new LimitClauseNode(new LiteralNode(1000, LiteralType.Integer)),
            LimitBy: new LimitByClauseNode(
                new LiteralNode(5, LiteralType.Integer),
                [new ColumnRefNode("user_id")]),
            Settings: [new SettingNode("max_threads", "4")]);

        return Verifier.Verify(_renderer.Render(node));
    }

    // --- AlterAction snapshot matrix ---
    //
    // One snapshot per AlterAction subtype rendered inside an AlterTableNode. The
    // 14-case RenderAlterAction switch in ClickHouseSqlRenderer is exercised by these,
    // pinning the rendered SQL so future renderer edits surface as reviewable diffs.

    private Task SnapshotAlter(AlterAction action) =>
        Verifier.Verify(_renderer.Render(new AlterTableNode(
            Database: "analytics",
            Table: "events",
            Actions: [action])));

    [Fact]
    public Task Alter_AddColumn() =>
        SnapshotAlter(new AddColumnAction(new ColumnDefNode("payload", new ChString())));

    [Fact]
    public Task Alter_AddColumn_WithAfter() =>
        SnapshotAlter(new AddColumnAction(
            new ColumnDefNode("payload", new ChString()),
            After: "id"));

    [Fact]
    public Task Alter_DropColumn() =>
        SnapshotAlter(new DropColumnAction("legacy_col"));

    [Fact]
    public Task Alter_ModifyColumn() =>
        SnapshotAlter(new ModifyColumnAction(new ColumnDefNode("count", new ChUInt64())));

    [Fact]
    public Task Alter_RenameColumn() =>
        SnapshotAlter(new RenameColumnAction("old_name", "new_name"));

    [Fact]
    public Task Alter_ModifyOrderBy() =>
        SnapshotAlter(new ModifyOrderByAction(["created_at", "id"]));

    [Fact]
    public Task Alter_ModifyTtl() =>
        SnapshotAlter(new ModifyTtlAction(
            [new TtlClause("created_at + INTERVAL 90 DAY", "DELETE")]));

    [Fact]
    public Task Alter_AddIndex() =>
        SnapshotAlter(new AddIndexAction(
            new SkippingIndexDef("idx_msg", "message", "tokenbf_v1(10240, 3, 0)", 4)));

    [Fact]
    public Task Alter_DropIndex() =>
        SnapshotAlter(new DropIndexAction("idx_msg"));

    [Fact]
    public Task Alter_AddProjection() =>
        SnapshotAlter(new AddProjectionAction(
            new ProjectionDef("proj_by_type",
                "SELECT type, count() GROUP BY type")));

    [Fact]
    public Task Alter_DropProjection() =>
        SnapshotAlter(new DropProjectionAction("proj_by_type"));

    [Fact]
    public Task Alter_ModifySetting() =>
        SnapshotAlter(new ModifySettingAction("index_granularity", "4096"));

    [Fact]
    public Task Alter_ResetSetting() =>
        SnapshotAlter(new ResetSettingAction("index_granularity"));

    [Fact]
    public Task Alter_CommentColumn() =>
        SnapshotAlter(new CommentColumnAction("payload", "now JSON-encoded"));

    [Fact]
    public Task Alter_CommentTable() =>
        SnapshotAlter(new CommentTableAction("wide events table"));

    [Fact]
    public Task Alter_MultipleActions_OneStatement()
    {
        // Multiple alter actions render as a comma-separated list in a single ALTER TABLE
        // statement — pin the exact formatting so it can't drift silently.
        var node = new AlterTableNode(
            Database: "analytics",
            Table: "events",
            Actions:
            [
                new AddColumnAction(new ColumnDefNode("first", new ChString())),
                new DropColumnAction("second"),
                new RenameColumnAction("third_old", "third_new"),
                new ModifySettingAction("index_granularity", "4096"),
            ]);

        return Verifier.Verify(_renderer.Render(node));
    }
}
