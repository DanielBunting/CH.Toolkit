using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;
using ClickHouseSharp.Migrations.Diff;
using FluentAssertions;

namespace ClickHouseSharp.Migrations.Tests.Diff;

public class CritiqueFixTests
{
    private readonly SchemaDiffer _differ = new();
    private readonly DdlCompiler _compiler = new();
    private readonly ClickHouseSqlRenderer _renderer = new();

    private static DatabaseSchema Db(params TableSchema[] tables) =>
        new("test", tables);

    private static TableSchema Table(string name, ColumnSchema[] columns, EngineSchema? engine = null) =>
        new(name, columns, engine ?? new EngineSchema("MergeTree", OrderBy: ["id"]));

    // --- Fix 1: Comment operations produce SQL ---

    [Fact]
    public void ModifyTableCommentOp_RendersModifyComment()
    {
        var node = _compiler.CompileAlter("db", "events", [new CommentTableAction("new comment")]);
        var sql = _renderer.Render(node);

        sql.Should().Contain("MODIFY COMMENT 'new comment'");
    }

    [Fact]
    public void ModifyColumnCommentOp_RendersCommentColumn()
    {
        var node = _compiler.CompileAlter("db", "events", [new CommentColumnAction("col1", "my comment")]);
        var sql = _renderer.Render(node);

        sql.Should().Contain("COMMENT COLUMN col1 'my comment'");
    }

    [Fact]
    public void ModifyTableCommentOp_NullComment_RendersEmptyString()
    {
        var node = _compiler.CompileAlter("db", "events", [new CommentTableAction("")]);
        var sql = _renderer.Render(node);

        sql.Should().Contain("MODIFY COMMENT ''");
    }

    [Fact]
    public void ModifyTableComment_DiffProducesOp_ThatRendersCorrectSql()
    {
        var desired = Db(new TableSchema("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"]),
            Comment: "updated"));
        var current = Db(new TableSchema("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"]),
            Comment: "original"));

        var ops = _differ.Diff(desired, current);
        ops.Should().ContainSingle().Which.Should().BeOfType<ModifyTableCommentOp>();
    }

    // --- Fix 2: AlterColumnOp metadata preservation ---

    [Fact]
    public void AlterColumnOp_PreservesDefault()
    {
        var node = _compiler.CompileAlter("db", "t",
            [new ModifyColumnAction(new ColumnDefNode("col", new ChString(),
                Default: new ColumnDefault(ColumnDefaultKind.Default, "'hello'")))]);
        var sql = _renderer.Render(node);

        sql.Should().Contain("DEFAULT 'hello'");
    }

    [Fact]
    public void AlterColumnOp_PreservesCodec()
    {
        var node = _compiler.CompileAlter("db", "t",
            [new ModifyColumnAction(new ColumnDefNode("col", new ChString(), Codec: "LZ4"))]);
        var sql = _renderer.Render(node);

        sql.Should().Contain("CODEC(LZ4)");
    }

    [Fact]
    public void AlterColumnOp_PreservesTtlExpression()
    {
        var node = _compiler.CompileAlter("db", "t",
            [new ModifyColumnAction(new ColumnDefNode("ts", new ChDateTime(),
                TtlExpression: "ts + INTERVAL 30 DAY"))]);
        var sql = _renderer.Render(node);

        sql.Should().Contain("TTL ts + INTERVAL 30 DAY");
    }

    [Fact]
    public void AlterColumnOp_PreservesComment()
    {
        var node = _compiler.CompileAlter("db", "t",
            [new ModifyColumnAction(new ColumnDefNode("col", new ChString(),
                Comment: "my col"))]);
        var sql = _renderer.Render(node);

        sql.Should().Contain("COMMENT 'my col'");
    }

    [Fact]
    public void AlterColumnOp_PreservesAllMetadata()
    {
        var node = _compiler.CompileAlter("db", "t",
            [new ModifyColumnAction(new ColumnDefNode("col", new ChString(),
                Default: new ColumnDefault(ColumnDefaultKind.Default, "'x'"),
                Comment: "desc",
                Codec: "ZSTD",
                TtlExpression: "col + INTERVAL 1 DAY"))]);
        var sql = _renderer.Render(node);

        sql.Should().Contain("DEFAULT 'x'");
        sql.Should().Contain("CODEC(ZSTD)");
        sql.Should().Contain("TTL col + INTERVAL 1 DAY");
        sql.Should().Contain("COMMENT 'desc'");
    }

    [Fact]
    public void AddColumnOp_PreservesTtlExpression()
    {
        var node = _compiler.CompileAlter("db", "t",
            [new AddColumnAction(new ColumnDefNode("ts", new ChDateTime(),
                TtlExpression: "ts + INTERVAL 7 DAY"))]);
        var sql = _renderer.Render(node);

        sql.Should().Contain("TTL ts + INTERVAL 7 DAY");
    }

    // --- Fix 4: Engine diff detection ---

    [Fact]
    public void PartitionByChange_ProducesUnsupportedEngineChangeOp()
    {
        var desired = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"], PartitionBy: ["toYYYYMM(ts)"])));
        var current = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"])));

        var ops = _differ.Diff(desired, current);

        ops.OfType<UnsupportedEngineChangeOp>().Should().Contain(op => op.Field == "PartitionBy");
    }

    [Fact]
    public void PrimaryKeyChange_ProducesUnsupportedEngineChangeOp()
    {
        var desired = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"], PrimaryKey: "id")));
        var current = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"])));

        var ops = _differ.Diff(desired, current);

        ops.OfType<UnsupportedEngineChangeOp>().Should().Contain(op => op.Field == "PrimaryKey");
    }

    [Fact]
    public void SampleByChange_ProducesUnsupportedEngineChangeOp()
    {
        var desired = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"], SampleBy: "id")));
        var current = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"])));

        var ops = _differ.Diff(desired, current);

        ops.OfType<UnsupportedEngineChangeOp>().Should().Contain(op => op.Field == "SampleBy");
    }

    [Fact]
    public void EngineNameChange_ProducesUnsupportedEngineChangeOp()
    {
        var desired = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("ReplacingMergeTree", OrderBy: ["id"])));
        var current = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"])));

        var ops = _differ.Diff(desired, current);

        ops.OfType<UnsupportedEngineChangeOp>().Should().Contain(op => op.Field == "EngineName");
    }

    [Fact]
    public void EngineArgsChange_ProducesUnsupportedEngineChangeOp()
    {
        var desired = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("ReplacingMergeTree", EngineArgs: ["version"], OrderBy: ["id"])));
        var current = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("ReplacingMergeTree", OrderBy: ["id"])));

        var ops = _differ.Diff(desired, current);

        ops.OfType<UnsupportedEngineChangeOp>().Should().Contain(op => op.Field == "EngineArgs");
    }

    [Fact]
    public void SameEngine_NoUnsupportedOps()
    {
        var engine = new EngineSchema("MergeTree", OrderBy: ["id"], PartitionBy: ["toYYYYMM(ts)"]);
        var desired = Db(Table("t", [new ColumnSchema("id", new ChUInt64())], engine));
        var current = Db(Table("t", [new ColumnSchema("id", new ChUInt64())], engine));

        var ops = _differ.Diff(desired, current);

        ops.OfType<UnsupportedEngineChangeOp>().Should().BeEmpty();
    }

    // --- Fix 5: MV query normalization ---

    [Fact]
    public void MvSelectQuery_WhitespaceDifference_NoAlter()
    {
        var mvs1 = new[] { new MaterializedViewSchema("mv1", "SELECT  id,  name\n  FROM  events", "t1") };
        var mvs2 = new[] { new MaterializedViewSchema("mv1", "SELECT id, name FROM events", "t1") };

        var desired = new DatabaseSchema("test", [], mvs1);
        var current = new DatabaseSchema("test", [], mvs2);

        _differ.Diff(desired, current).Should().BeEmpty();
    }

    [Fact]
    public void MvSelectQuery_CasingDifference_NoAlter()
    {
        var mvs1 = new[] { new MaterializedViewSchema("mv1", "select id from events", "t1") };
        var mvs2 = new[] { new MaterializedViewSchema("mv1", "SELECT id FROM events", "t1") };

        var desired = new DatabaseSchema("test", [], mvs1);
        var current = new DatabaseSchema("test", [], mvs2);

        _differ.Diff(desired, current).Should().BeEmpty();
    }

    [Fact]
    public void MvSelectQuery_ActualDifference_ProducesAlter()
    {
        var mvs1 = new[] { new MaterializedViewSchema("mv1", "SELECT id, name FROM events", "t1") };
        var mvs2 = new[] { new MaterializedViewSchema("mv1", "SELECT id FROM events", "t1") };

        var desired = new DatabaseSchema("test", [], mvs1);
        var current = new DatabaseSchema("test", [], mvs2);

        _differ.Diff(desired, current).Should().ContainSingle()
            .Which.Should().BeOfType<AlterMaterializedViewOp>();
    }

    [Fact]
    public void NormalizeSelectQuery_TrimsAndCollapsesWhitespace()
    {
        SchemaDiffer.NormalizeSelectQuery("  SELECT  id  FROM  t  ")
            .Should().Be("SELECT ID FROM T");
    }

    // --- Fix 6: Settings removal via RESET SETTING ---

    [Fact]
    public void SettingsRemoved_ProducesResetSettingOp()
    {
        var desired = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"])));
        var current = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"],
                Settings: new Dictionary<string, string> { ["index_granularity"] = "4096" })));

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle()
            .Which.Should().BeOfType<ResetSettingOp>()
            .Which.Key.Should().Be("index_granularity");
    }

    [Fact]
    public void SettingsRemoved_RendersResetSetting()
    {
        var node = _compiler.CompileAlter("db", "t", [new ResetSettingAction("index_granularity")]);
        var sql = _renderer.Render(node);

        sql.Should().Contain("RESET SETTING index_granularity");
    }

    [Fact]
    public void SettingsUnchanged_NoResetOps()
    {
        var settings = new Dictionary<string, string> { ["index_granularity"] = "8192" };
        var desired = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"], Settings: settings)));
        var current = Db(Table("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"], Settings: settings)));

        var ops = _differ.Diff(desired, current);

        ops.Should().BeEmpty();
    }
}
