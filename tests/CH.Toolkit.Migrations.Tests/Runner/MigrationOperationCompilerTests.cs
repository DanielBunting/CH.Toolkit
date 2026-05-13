using System.Text.RegularExpressions;
using CH.Toolkit.Migrations.Runner;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Migrations.Tests.Runner;

public class MigrationOperationCompilerTests
{
    private readonly DdlCompiler _compiler = new();
    private readonly ClickHouseSqlRenderer _renderer = new();

    private sealed class LambdaMigration : MigrationBase
    {
        private readonly string _id;
        private readonly Action<MigrationBuilder> _up;
        public LambdaMigration(string id, Action<MigrationBuilder> up) { _id = id; _up = up; }
        public override string Id => _id;
        public override string Name => _id;
        public override void Migrate(MigrationBuilder b) => _up(b);
    }

    // --- Checksum tests (existing) ---

    [Fact]
    public void ComputeChecksum_SameMigrationBody_IsStableAcrossInvocations()
    {
        var m = new LambdaMigration("001", b => b.CreateTable("t", t => t
            .Column("id", "UInt64").MergeTree().OrderBy("id")));

        var a = MigrationOperationCompiler.ComputeChecksum(m);
        var b = MigrationOperationCompiler.ComputeChecksum(m);
        a.Should().Be(b);
    }

    [Fact]
    public void ComputeChecksum_DifferentMigrationBodies_AreDifferent()
    {
        var m1 = new LambdaMigration("001", b => b.CreateTable("t1", t => t
            .Column("id", "UInt64").MergeTree().OrderBy("id")));
        var m2 = new LambdaMigration("001", b => b.CreateTable("t2", t => t
            .Column("id", "UInt64").MergeTree().OrderBy("id")));

        MigrationOperationCompiler.ComputeChecksum(m1)
            .Should().NotBe(MigrationOperationCompiler.ComputeChecksum(m2));
    }

    [Fact]
    public void ComputeChecksum_IsLowercaseHex64()
    {
        var m = new LambdaMigration("001", b => b.CreateTable("t", t => t
            .Column("id", "UInt64").MergeTree().OrderBy("id")));

        var sum = MigrationOperationCompiler.ComputeChecksum(m);
        Regex.IsMatch(sum, "^[a-f0-9]{64}$").Should().BeTrue();
    }

    [Fact]
    public void ComputeChecksum_OperationOrderMatters_SwappedOpsProduceDifferentChecksum()
    {
        var m1 = new LambdaMigration("001", b =>
        {
            b.Sql("SELECT 1");
            b.Sql("SELECT 2");
        });
        var m2 = new LambdaMigration("001", b =>
        {
            b.Sql("SELECT 2");
            b.Sql("SELECT 1");
        });

        MigrationOperationCompiler.ComputeChecksum(m1)
            .Should().NotBe(MigrationOperationCompiler.ComputeChecksum(m2));
    }

    // --- Custom handler precedence (existing) ---

    [Fact]
    public void CompileToSql_CustomHandlerWins_OverBuiltInDispatch()
    {
        var op = new CreateTableOp(new TableSchema(
            Name: "t",
            Columns: [new ColumnSchema("id", new ChUInt64())],
            Engine: new EngineSchema("MergeTree", OrderBy: ["id"])));

        var customHandler = new CapturingHandler();

        var sql = MigrationOperationCompiler.CompileToSql(
            op, _compiler, _renderer, "db", [customHandler]);

        sql.Should().Equal("CUSTOM_REPLACED");
        customHandler.HandledOps.Should().ContainSingle()
            .Which.Should().BeSameAs(op);
    }

    [Fact]
    public void CompileToSql_NonMatchingCustomHandler_FallsThroughToBuiltInDispatch()
    {
        var op = new DropTableOp("doomed");
        var handler = new NeverHandlesHandler();

        var sql = MigrationOperationCompiler.CompileToSql(
            op, _compiler, _renderer, "db", [handler]);

        sql.Should().ContainSingle();
        sql[0].Should().StartWith("DROP TABLE");
        handler.HandledOps.Should().BeEmpty();
    }

    private sealed class CapturingHandler : ICustomOperationHandler
    {
        public List<SchemaOperation> HandledOps { get; } = [];
        public bool CanHandle(SchemaOperation op) => op is CreateTableOp;
        public IReadOnlyList<string> CompileSql(SchemaOperation op, string database)
        {
            HandledOps.Add(op);
            return ["CUSTOM_REPLACED"];
        }
    }

    private sealed class NeverHandlesHandler : ICustomOperationHandler
    {
        public List<SchemaOperation> HandledOps { get; } = [];
        public bool CanHandle(SchemaOperation op) => false;
        public IReadOnlyList<string> CompileSql(SchemaOperation op, string database)
        {
            HandledOps.Add(op);
            return ["SHOULD_NOT_BE_CALLED"];
        }
    }

    // --- Per-operation dispatch matrix ---
    //
    // One test per SchemaOperation subtype in MigrationOperationCompiler.CompileOperation.
    // Each asserts (a) the produced SqlNode list shape and types, and (b) that rendering
    // the nodes yields the expected SQL tokens. Together these cover every case of the
    // 23-case switch plus the two AlterMaterializedViewOp branches and the throw path.

    [Fact]
    public void CompileOperation_CreateTableOp_ProducesCreateTableNode()
    {
        var op = new CreateTableOp(NewTable("events"));

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        nodes.Should().ContainSingle().Which.Should().BeOfType<CreateTableNode>();
        _renderer.Render(nodes[0]).Should().Contain("CREATE TABLE IF NOT EXISTS db.events");
    }

    [Fact]
    public void CompileOperation_DropTableOp_ProducesDropTableNode()
    {
        var op = new DropTableOp("events");

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        nodes.Should().ContainSingle().Which.Should().BeOfType<DropTableNode>();
        _renderer.Render(nodes[0]).Should().Be("DROP TABLE IF EXISTS db.events");
    }

    [Fact]
    public void CompileOperation_AddColumnOp_ProducesAlterTableWithAddColumn()
    {
        var op = new AddColumnOp("events", new ColumnSchema("payload", new ChString()));

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        nodes.Should().ContainSingle().Which.Should().BeOfType<AlterTableNode>();
        var sql = _renderer.Render(nodes[0]);
        sql.Should().Contain("ALTER TABLE db.events");
        sql.Should().Contain("ADD COLUMN payload String");
    }

    [Fact]
    public void CompileOperation_DropColumnOp_ProducesAlterTableWithDropColumn()
    {
        var op = new DropColumnOp("events", "payload");

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("ALTER TABLE db.events");
        sql.Should().Contain("DROP COLUMN");
        sql.Should().Contain("payload");
    }

    [Fact]
    public void CompileOperation_AlterColumnOp_ProducesAlterTableWithModifyColumn()
    {
        var op = new AlterColumnOp(
            "events",
            OldColumn: new ColumnSchema("count", new ChUInt32()),
            NewColumn: new ColumnSchema("count", new ChUInt64()));

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("ALTER TABLE db.events");
        sql.Should().Contain("MODIFY COLUMN count UInt64");
    }

    [Fact]
    public void CompileOperation_RenameColumnOp_ProducesAlterTableWithRenameColumn()
    {
        var op = new RenameColumnOp("events", "old_col", "new_col");

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("RENAME COLUMN");
        sql.Should().Contain("old_col");
        sql.Should().Contain("new_col");
    }

    [Fact]
    public void CompileOperation_AddIndexOp_ProducesAlterTableWithAddIndex()
    {
        var op = new AddIndexOp("events",
            new SkippingIndexDef("idx_msg", "message", "set(100)", 4));

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("ADD INDEX");
        sql.Should().Contain("idx_msg");
        sql.Should().Contain("set(100)");
    }

    [Fact]
    public void CompileOperation_DropIndexOp_ProducesAlterTableWithDropIndex()
    {
        var op = new DropIndexOp("events", "idx_msg");

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("DROP INDEX");
        sql.Should().Contain("idx_msg");
    }

    [Fact]
    public void CompileOperation_AddProjectionOp_ProducesAlterTableWithAddProjection()
    {
        var op = new AddProjectionOp("events",
            new ProjectionDef("proj_type", "SELECT type, count() GROUP BY type"));

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("ADD PROJECTION");
        sql.Should().Contain("proj_type");
    }

    [Fact]
    public void CompileOperation_DropProjectionOp_ProducesAlterTableWithDropProjection()
    {
        var op = new DropProjectionOp("events", "proj_type");

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("DROP PROJECTION");
        sql.Should().Contain("proj_type");
    }

    [Fact]
    public void CompileOperation_ModifyOrderByOp_ProducesAlterTableWithModifyOrderBy()
    {
        var op = new ModifyOrderByOp("events", ["created_at", "id"]);

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("MODIFY ORDER BY (created_at, id)");
    }

    [Fact]
    public void CompileOperation_ModifyTtlOp_ProducesAlterTableWithModifyTtl()
    {
        var op = new ModifyTtlOp("events",
            [new TtlClause("ts + INTERVAL 30 DAY", "DELETE")]);

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("MODIFY TTL");
        sql.Should().Contain("ts + INTERVAL 30 DAY DELETE");
    }

    [Fact]
    public void CompileOperation_ModifySettingOp_ProducesAlterTableWithModifySetting()
    {
        var op = new ModifySettingOp("events", "index_granularity", "4096");

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("MODIFY SETTING index_granularity = 4096");
    }

    [Fact]
    public void CompileOperation_ResetSettingOp_ProducesAlterTableWithResetSetting()
    {
        var op = new ResetSettingOp("events", "index_granularity");

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("RESET SETTING index_granularity");
    }

    [Fact]
    public void CompileOperation_ModifyColumnCommentOp_ProducesAlterTableWithCommentColumn()
    {
        var op = new ModifyColumnCommentOp("events", "payload", "now JSON-encoded");

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("COMMENT COLUMN");
        sql.Should().Contain("payload");
        sql.Should().Contain("now JSON-encoded");
    }

    [Fact]
    public void CompileOperation_ModifyColumnCommentOp_NullComment_RendersEmptyString()
    {
        var op = new ModifyColumnCommentOp("events", "payload", null);

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("COMMENT COLUMN");
        sql.Should().Contain("''");
    }

    [Fact]
    public void CompileOperation_ModifyTableCommentOp_ProducesAlterTableWithModifyComment()
    {
        var op = new ModifyTableCommentOp("events", "wide events table");

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        var sql = _renderer.Render(nodes.Single());
        sql.Should().Contain("MODIFY COMMENT");
        sql.Should().Contain("wide events table");
    }

    [Fact]
    public void CompileOperation_CreateMaterializedViewOp_ProducesCreateMaterializedViewNode()
    {
        var op = new CreateMaterializedViewOp(new MaterializedViewSchema(
            Name: "mv_daily",
            SelectQuery: "SELECT toDate(ts) AS day, count() AS cnt FROM events GROUP BY day",
            TargetTable: "events_daily"));

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        nodes.Should().ContainSingle().Which.Should().BeOfType<CreateMaterializedViewNode>();
        _renderer.Render(nodes[0])
            .Should().Contain("CREATE MATERIALIZED VIEW IF NOT EXISTS db.mv_daily");
    }

    [Fact]
    public void CompileOperation_DropMaterializedViewOp_ProducesDropMaterializedViewNode()
    {
        var op = new DropMaterializedViewOp("mv_daily");

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        nodes.Should().ContainSingle().Which.Should().BeOfType<DropMaterializedViewNode>();
        _renderer.Render(nodes[0]).Should().Be("DROP VIEW IF EXISTS db.mv_daily");
    }

    [Fact]
    public void CompileOperation_AlterMaterializedViewOp_OnlySelectChanged_ProducesAlterMaterializedViewQueryNode()
    {
        // Identical view shape, only SelectQuery differs -> single MODIFY QUERY node.
        var oldView = new MaterializedViewSchema("mv_daily",
            SelectQuery: "SELECT 1",
            TargetTable: "target",
            Engine: new EngineSchema("MergeTree", OrderBy: ["day"]));
        var newView = oldView with { SelectQuery = "SELECT 2" };

        var op = new AlterMaterializedViewOp("mv_daily", oldView, newView);

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        nodes.Should().ContainSingle().Which.Should().BeOfType<AlterMaterializedViewQueryNode>();
        var sql = _renderer.Render(nodes[0]);
        sql.Should().Contain("ALTER TABLE db.mv_daily");
        sql.Should().Contain("MODIFY QUERY SELECT 2");
    }

    [Fact]
    public void CompileOperation_AlterMaterializedViewOp_StructuralChange_ProducesDropPlusCreate()
    {
        // Engine differs -> structural change, must DROP + CREATE.
        var oldView = new MaterializedViewSchema("mv_daily",
            SelectQuery: "SELECT 1",
            Engine: new EngineSchema("MergeTree", OrderBy: ["day"]));
        var newView = oldView with
        {
            Engine = new EngineSchema("SummingMergeTree", OrderBy: ["day"]),
        };

        var op = new AlterMaterializedViewOp("mv_daily", oldView, newView);

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        nodes.Should().HaveCount(2);
        nodes[0].Should().BeOfType<DropMaterializedViewNode>();
        nodes[1].Should().BeOfType<CreateMaterializedViewNode>();

        var joined = string.Join("\n", nodes.Select(_renderer.Render));
        joined.Should().Contain("DROP VIEW");
        joined.Should().Contain("CREATE MATERIALIZED VIEW");
        joined.Should().Contain("SummingMergeTree");
    }

    [Fact]
    public void CompileOperation_CreateDictionaryOp_ProducesCreateDictionaryNodeWithOrReplace()
    {
        var op = new CreateDictionaryOp(NewDictionary("country_codes"));

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        nodes.Should().ContainSingle().Which.Should().BeOfType<CreateDictionaryNode>();
        var sql = _renderer.Render(nodes[0]);
        // Migration path uses orReplace: true (in-place migration, not first-create).
        sql.Should().Contain("CREATE OR REPLACE DICTIONARY db.country_codes");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    [Fact]
    public void CompileOperation_DropDictionaryOp_ProducesDropDictionaryNode()
    {
        var op = new DropDictionaryOp("country_codes");

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        nodes.Should().ContainSingle().Which.Should().BeOfType<DropDictionaryNode>();
        _renderer.Render(nodes[0]).Should().Be("DROP DICTIONARY IF EXISTS db.country_codes");
    }

    [Fact]
    public void CompileOperation_UnsupportedEngineChangeOp_ThrowsNotSupportedException()
    {
        var op = new UnsupportedEngineChangeOp(
            TableName: "events",
            Field: "EngineName",
            Current: "MergeTree",
            Desired: "ReplacingMergeTree");

        var act = () => MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*EngineName*events*MergeTree*ReplacingMergeTree*manual table rebuild*");
    }

    [Fact]
    public void CompileOperation_RawSqlOp_ProducesRawSqlNodePreservingText()
    {
        var op = new RawSqlOp("OPTIMIZE TABLE events FINAL");

        var nodes = MigrationOperationCompiler.CompileOperation(op, _compiler, "db");

        nodes.Should().ContainSingle().Which.Should().BeOfType<RawSqlNode>();
        _renderer.Render(nodes[0]).Should().Contain("OPTIMIZE TABLE events FINAL");
    }

    // --- helpers ---

    private static TableSchema NewTable(string name) =>
        new(name,
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"]));

    private static DictionarySchema NewDictionary(string name) =>
        new(
            Name: name,
            PrimaryKeys: ["id"],
            Attributes: [new DictionaryAttribute("value", new ChString())],
            Source: new DictionarySourceConfig("CLICKHOUSE", new Dictionary<string, string>
            {
                ["DB"] = "src_db", ["TABLE"] = "src_t"
            }),
            Layout: new DictionaryLayout("FLAT"),
            Lifetime: new DictionaryLifetime(0, 300));
}
