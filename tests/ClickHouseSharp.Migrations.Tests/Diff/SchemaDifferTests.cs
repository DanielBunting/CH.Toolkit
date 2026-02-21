using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;
using ClickHouseSharp.Migrations.Diff;
using FluentAssertions;

namespace ClickHouseSharp.Migrations.Tests.Diff;

public class SchemaDifferTests
{
    private readonly SchemaDiffer _differ = new();

    private static DatabaseSchema Db(params TableSchema[] tables) =>
        new("test", tables);

    private static TableSchema Table(string name, ColumnSchema[] columns, string[]? orderBy = null) =>
        new(name, columns, new EngineSchema("MergeTree", OrderBy: orderBy ?? ["id"]));

    [Fact]
    public void NewTable_ProducesCreateTableOp()
    {
        var desired = Db(Table("events", [new ColumnSchema("id", new ChUInt64())]));
        var current = Db();

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<CreateTableOp>()
            .Which.Table.Name.Should().Be("events");
    }

    [Fact]
    public void DroppedTable_ProducesDropTableOp()
    {
        var desired = Db();
        var current = Db(Table("old_table", [new ColumnSchema("id", new ChUInt64())]));

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<DropTableOp>()
            .Which.TableName.Should().Be("old_table");
    }

    [Fact]
    public void AddedColumn_ProducesAddColumnOp()
    {
        var desired = Db(Table("t", [
            new ColumnSchema("id", new ChUInt64()),
            new ColumnSchema("name", new ChString())
        ]));
        var current = Db(Table("t", [new ColumnSchema("id", new ChUInt64())]));

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<AddColumnOp>()
            .Which.Column.Name.Should().Be("name");
    }

    [Fact]
    public void DroppedColumn_ProducesDropColumnOp()
    {
        var desired = Db(Table("t", [new ColumnSchema("id", new ChUInt64())]));
        var current = Db(Table("t", [
            new ColumnSchema("id", new ChUInt64()),
            new ColumnSchema("old_col", new ChString())
        ]));

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<DropColumnOp>()
            .Which.ColumnName.Should().Be("old_col");
    }

    [Fact]
    public void AlteredColumn_TypeChange_ProducesAlterColumnOp()
    {
        var desired = Db(Table("t", [new ColumnSchema("id", new ChUInt64())]));
        var current = Db(Table("t", [new ColumnSchema("id", new ChUInt32())]));

        var ops = _differ.Diff(desired, current);

        var alter = ops.Should().ContainSingle().Which.Should().BeOfType<AlterColumnOp>().Subject;
        alter.OldColumn.Type.Should().Be(new ChUInt32());
        alter.NewColumn.Type.Should().Be(new ChUInt64());
    }

    [Fact]
    public void AlteredColumn_DefaultChange_ProducesAlterColumnOp()
    {
        var desired = Db(Table("t", [
            new ColumnSchema("val", new ChString(), Default: new ColumnDefault(ColumnDefaultKind.Default, "'new'"))
        ], orderBy: ["val"]));
        var current = Db(Table("t", [
            new ColumnSchema("val", new ChString(), Default: new ColumnDefault(ColumnDefaultKind.Default, "'old'"))
        ], orderBy: ["val"]));

        var ops = _differ.Diff(desired, current);
        ops.Should().ContainSingle().Which.Should().BeOfType<AlterColumnOp>();
    }

    [Fact]
    public void AddedIndex_ProducesAddIndexOp()
    {
        var desired = Db(new TableSchema("t",
            [new ColumnSchema("id", new ChUInt64()), new ColumnSchema("name", new ChString())],
            new EngineSchema("MergeTree", OrderBy: ["id"]),
            Indexes: [new SkippingIndexDef("idx_name", "name", "set(100)", 4)]
        ));
        var current = Db(Table("t", [new ColumnSchema("id", new ChUInt64()), new ColumnSchema("name", new ChString())]));

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<AddIndexOp>()
            .Which.Index.Name.Should().Be("idx_name");
    }

    [Fact]
    public void DroppedIndex_ProducesDropIndexOp()
    {
        var desired = Db(Table("t", [new ColumnSchema("id", new ChUInt64()), new ColumnSchema("name", new ChString())]));
        var current = Db(new TableSchema("t",
            [new ColumnSchema("id", new ChUInt64()), new ColumnSchema("name", new ChString())],
            new EngineSchema("MergeTree", OrderBy: ["id"]),
            Indexes: [new SkippingIndexDef("idx_name", "name", "set(100)", 4)]
        ));

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<DropIndexOp>()
            .Which.IndexName.Should().Be("idx_name");
    }

    [Fact]
    public void AddedProjection_ProducesAddProjectionOp()
    {
        var desired = Db(new TableSchema("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"]),
            Projections: [new ProjectionDef("proj", "SELECT id, count() GROUP BY id")]
        ));
        var current = Db(Table("t", [new ColumnSchema("id", new ChUInt64())]));

        var ops = _differ.Diff(desired, current);
        ops.Should().ContainSingle().Which.Should().BeOfType<AddProjectionOp>();
    }

    [Fact]
    public void OrderByChange_ProducesModifyOrderByOp()
    {
        var desired = Db(Table("t", [
            new ColumnSchema("id", new ChUInt64()),
            new ColumnSchema("ts", new ChDateTime())
        ], orderBy: ["id", "ts"]));
        var current = Db(Table("t", [
            new ColumnSchema("id", new ChUInt64()),
            new ColumnSchema("ts", new ChDateTime())
        ], orderBy: ["id"]));

        var ops = _differ.Diff(desired, current);
        ops.Should().ContainSingle().Which.Should().BeOfType<ModifyOrderByOp>();
    }

    [Fact]
    public void IdenticalSchemas_ProducesNoOps()
    {
        var schema = Db(Table("t", [new ColumnSchema("id", new ChUInt64())]));
        var ops = _differ.Diff(schema, schema);
        ops.Should().BeEmpty();
    }

    [Fact]
    public void MultipleChanges_OrderedCorrectly()
    {
        var desired = Db(
            Table("new_table", [new ColumnSchema("id", new ChUInt64())]),
            Table("existing", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("new_col", new ChString())
            ])
        );
        var current = Db(
            Table("existing", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("old_col", new ChString())
            ]),
            Table("old_table", [new ColumnSchema("id", new ChUInt64())])
        );

        var ops = _differ.Diff(desired, current);

        // Should be: CreateTable, AddColumn, DropColumn, DropTable
        ops.Should().HaveCount(4);
        ops[0].Should().BeOfType<CreateTableOp>();
        ops[1].Should().BeOfType<AddColumnOp>();
        ops[2].Should().BeOfType<DropColumnOp>();
        ops[3].Should().BeOfType<DropTableOp>();
    }

    [Fact]
    public void TableCommentChange_ProducesModifyTableCommentOp()
    {
        var desired = Db(new TableSchema("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"]),
            Comment: "new comment"
        ));
        var current = Db(new TableSchema("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"]),
            Comment: "old comment"
        ));

        var ops = _differ.Diff(desired, current);
        ops.Should().ContainSingle().Which.Should().BeOfType<ModifyTableCommentOp>();
    }

    [Fact]
    public void SettingsChange_ProducesModifySettingOp()
    {
        var desired = Db(new TableSchema("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"],
                Settings: new Dictionary<string, string> { ["index_granularity"] = "4096" })
        ));
        var current = Db(new TableSchema("t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"],
                Settings: new Dictionary<string, string> { ["index_granularity"] = "8192" })
        ));

        var ops = _differ.Diff(desired, current);
        var modifySetting = ops.Should().ContainSingle().Which.Should().BeOfType<ModifySettingOp>().Subject;
        modifySetting.Key.Should().Be("index_granularity");
        modifySetting.Value.Should().Be("4096");
    }

    // --- Materialized View helpers ---

    private static DatabaseSchema DbWithMvs(TableSchema[] tables, MaterializedViewSchema[] mvs) =>
        new("test", tables, mvs);

    private static MaterializedViewSchema Mv(string name, string selectQuery, string? targetTable = null, EngineSchema? engine = null) =>
        new(name, selectQuery, targetTable, engine);

    // --- Materialized View tests ---

    [Fact]
    public void Diff_NewMaterializedView_ProducesCreateOp()
    {
        var desired = DbWithMvs([], [Mv("mv1", "SELECT 1", targetTable: "t1")]);
        var current = DbWithMvs([], []);

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<CreateMaterializedViewOp>()
            .Which.View.Name.Should().Be("mv1");
    }

    [Fact]
    public void Diff_DroppedMaterializedView_ProducesDropOp()
    {
        var desired = DbWithMvs([], []);
        var current = DbWithMvs([], [Mv("mv1", "SELECT 1", targetTable: "t1")]);

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<DropMaterializedViewOp>()
            .Which.ViewName.Should().Be("mv1");
    }

    [Fact]
    public void Diff_UnchangedMaterializedView_NoOps()
    {
        var mvs = new[] { Mv("mv1", "SELECT 1", targetTable: "t1") };
        var desired = DbWithMvs([], mvs);
        var current = DbWithMvs([], mvs);

        _differ.Diff(desired, current).Should().BeEmpty();
    }

    [Fact]
    public void Diff_MvSelectChanged_ProducesAlterOp()
    {
        var desired = DbWithMvs([], [Mv("mv1", "SELECT 2", targetTable: "t1")]);
        var current = DbWithMvs([], [Mv("mv1", "SELECT 1", targetTable: "t1")]);

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<AlterMaterializedViewOp>();
        var alter = (AlterMaterializedViewOp)ops[0];
        alter.ViewName.Should().Be("mv1");
        alter.OldView.SelectQuery.Should().Be("SELECT 1");
        alter.NewView.SelectQuery.Should().Be("SELECT 2");
    }

    [Fact]
    public void Diff_MvEngineChanged_ProducesAlterOp()
    {
        var desired = DbWithMvs([], [Mv("mv1", "SELECT 1", engine: new EngineSchema("SummingMergeTree", OrderBy: ["id"]))]);
        var current = DbWithMvs([], [Mv("mv1", "SELECT 1", engine: new EngineSchema("MergeTree", OrderBy: ["id"]))]);

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<AlterMaterializedViewOp>();
    }

    [Fact]
    public void Diff_MvCreatedAfterSourceTable()
    {
        var table = Table("events", [new ColumnSchema("id", new ChUInt64())]);
        var desired = DbWithMvs([table], [Mv("mv1", "SELECT 1", targetTable: "events")]);
        var current = DbWithMvs([], []);

        var ops = _differ.Diff(desired, current);

        ops.Should().HaveCount(2);
        ops[0].Should().BeOfType<CreateTableOp>();
        ops[1].Should().BeOfType<CreateMaterializedViewOp>();
    }

    [Fact]
    public void Diff_MvDroppedBeforeSourceTable()
    {
        var table = Table("events", [new ColumnSchema("id", new ChUInt64())]);
        var desired = DbWithMvs([], []);
        var current = DbWithMvs([table], [Mv("mv1", "SELECT 1", targetTable: "events")]);

        var ops = _differ.Diff(desired, current);

        ops.Should().HaveCount(2);
        ops[0].Should().BeOfType<DropMaterializedViewOp>();
        ops[1].Should().BeOfType<DropTableOp>();
    }

    [Fact]
    public void Diff_AlterMvAppearsAfterCreateMv()
    {
        var desired = DbWithMvs([], [
            Mv("mv_new", "SELECT 1", targetTable: "t1"),
            Mv("mv_changed", "SELECT 2", targetTable: "t1")
        ]);
        var current = DbWithMvs([], [
            Mv("mv_changed", "SELECT 1", targetTable: "t1")
        ]);

        var ops = _differ.Diff(desired, current);

        ops.Should().HaveCount(2);
        ops[0].Should().BeOfType<CreateMaterializedViewOp>();
        ops[1].Should().BeOfType<AlterMaterializedViewOp>();
    }

    // --- Dictionary helpers ---

    private static DictionarySchema Dict(string name, string layoutType = "FLAT") =>
        new(name, ["id"],
            [new DictionaryAttribute("val", new ChString())],
            new DictionarySourceConfig("CLICKHOUSE", new Dictionary<string, string> { ["DB"] = "db", ["TABLE"] = "t" }),
            new DictionaryLayout(layoutType),
            new DictionaryLifetime(0, 300));

    private static DatabaseSchema DbWithDicts(TableSchema[] tables, DictionarySchema[] dicts) =>
        new("test", tables, [], dicts);

    // --- Dictionary tests ---

    [Fact]
    public void Diff_NewDictionary_ProducesCreateDictionaryOp()
    {
        var desired = DbWithDicts([], [Dict("dict1")]);
        var current = DbWithDicts([], []);

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<CreateDictionaryOp>()
            .Which.Dictionary.Name.Should().Be("dict1");
    }

    [Fact]
    public void Diff_DroppedDictionary_ProducesDropDictionaryOp()
    {
        var desired = DbWithDicts([], []);
        var current = DbWithDicts([], [Dict("dict1")]);

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<DropDictionaryOp>()
            .Which.DictionaryName.Should().Be("dict1");
    }

    [Fact]
    public void Diff_ChangedDictionary_ProducesCreateDictionaryOp()
    {
        var desired = DbWithDicts([], [Dict("dict1", "HASHED")]);
        var current = DbWithDicts([], [Dict("dict1", "FLAT")]);

        var ops = _differ.Diff(desired, current);

        ops.Should().ContainSingle().Which.Should().BeOfType<CreateDictionaryOp>();
    }

    [Fact]
    public void Diff_UnchangedDictionary_NoOps()
    {
        var dict = Dict("dict1");
        var desired = DbWithDicts([], [dict]);
        var current = DbWithDicts([], [dict]);

        _differ.Diff(desired, current).Should().BeEmpty();
    }
}
