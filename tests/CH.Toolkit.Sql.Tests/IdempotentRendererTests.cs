using CH.Toolkit.Sql;
using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Sql.Tests;

/// <summary>
/// Verifies that <see cref="ClickHouseSqlRenderer"/> in <see cref="ClickHouseRendererOptions.Idempotent"/>
/// mode emits <c>IF [NOT] EXISTS</c> on every CREATE / DROP / ALTER ADD/DROP statement that supports it,
/// regardless of node-level flags. Default mode is verified to be unchanged.
/// </summary>
public class IdempotentRendererTests
{
    private readonly ClickHouseSqlRenderer _idempotent = new(new ClickHouseRendererOptions { Idempotent = true });
    private readonly ClickHouseSqlRenderer _default = new();

    // ─────────────────────────────────────── CREATE TABLE ───────────────────────────────────────

    [Fact]
    public void CreateTable_Idempotent_EmitsIfNotExists_EvenWhenNodeFlagFalse()
    {
        var node = new CreateTableNode(
            Database: "db", Table: "t",
            Columns: [new ColumnDefNode("id", new ChUInt64())],
            Engine: new EngineClause("MergeTree", OrderBy: ["id"]),
            IfNotExists: false);

        _idempotent.Render(node).Should().Contain("CREATE TABLE IF NOT EXISTS db.t");
    }

    [Fact]
    public void CreateTable_DefaultMode_OmitsIfNotExists_WhenNodeFlagFalse()
    {
        var node = new CreateTableNode(
            Database: "db", Table: "t",
            Columns: [new ColumnDefNode("id", new ChUInt64())],
            Engine: new EngineClause("MergeTree", OrderBy: ["id"]),
            IfNotExists: false);

        _default.Render(node).Should().NotContain("IF NOT EXISTS");
    }

    // ─────────────────────────────────────── DROP TABLE ───────────────────────────────────────

    [Fact]
    public void DropTable_Idempotent_EmitsIfExists_EvenWhenNodeFlagFalse()
    {
        var node = new DropTableNode("db", "t", IfExists: false);

        _idempotent.Render(node).Should().Be("DROP TABLE IF EXISTS db.t");
    }

    [Fact]
    public void DropTable_DefaultMode_OmitsIfExists_WhenNodeFlagFalse()
    {
        var node = new DropTableNode("db", "t", IfExists: false);

        _default.Render(node).Should().Be("DROP TABLE db.t");
    }

    // ──────────────────────────── CREATE / DROP MATERIALIZED VIEW ────────────────────────────

    [Fact]
    public void CreateMaterializedView_Idempotent_EmitsIfNotExists()
    {
        var node = new CreateMaterializedViewNode(
            Database: "db", ViewName: "mv", SelectQuery: "SELECT 1",
            IfNotExists: false);

        _idempotent.Render(node).Should().Contain("CREATE MATERIALIZED VIEW IF NOT EXISTS db.mv");
    }

    [Fact]
    public void DropMaterializedView_Idempotent_EmitsIfExists()
    {
        var node = new DropMaterializedViewNode("db", "mv", IfExists: false);

        _idempotent.Render(node).Should().Be("DROP VIEW IF EXISTS db.mv");
    }

    // ─────────────────────────────── CREATE / DROP DICTIONARY ───────────────────────────────

    [Fact]
    public void CreateDictionary_Idempotent_EmitsIfNotExists()
    {
        var node = new CreateDictionaryNode(
            Database: "db", DictionaryName: "d",
            PrimaryKeys: ["k"],
            Attributes: [new DictionaryAttributeNode("v", "String")],
            SourceType: "CLICKHOUSE",
            SourceSettings: new Dictionary<string, string> { ["HOST"] = "localhost" },
            LayoutType: "FLAT",
            LayoutParameters: null,
            LifetimeMin: 30, LifetimeMax: 300,
            IfNotExists: false);

        _idempotent.Render(node).Should().Contain("CREATE DICTIONARY IF NOT EXISTS db.d");
    }

    [Fact]
    public void DropDictionary_Idempotent_EmitsIfExists()
    {
        var node = new DropDictionaryNode("db", "d", IfExists: false);

        _idempotent.Render(node).Should().Be("DROP DICTIONARY IF EXISTS db.d");
    }

    // ─────────────────────────────────── ALTER ADD COLUMN ───────────────────────────────────

    [Fact]
    public void AlterTable_AddColumn_Idempotent_EmitsIfNotExists()
    {
        var node = new AlterTableNode("db", "t",
            [new AddColumnAction(new ColumnDefNode("name", new ChString()))]);

        _idempotent.Render(node).Should().Contain("ADD COLUMN IF NOT EXISTS name String");
    }

    [Fact]
    public void AlterTable_AddColumn_DefaultMode_OmitsIfNotExists()
    {
        var node = new AlterTableNode("db", "t",
            [new AddColumnAction(new ColumnDefNode("name", new ChString()))]);

        var sql = _default.Render(node);
        sql.Should().Contain("ADD COLUMN name String");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    [Fact]
    public void AlterTable_AddColumnWithAfter_Idempotent_KeepsAfterClause()
    {
        var node = new AlterTableNode("db", "t",
            [new AddColumnAction(new ColumnDefNode("name", new ChString()), After: "id")]);

        var sql = _idempotent.Render(node);
        sql.Should().Contain("ADD COLUMN IF NOT EXISTS name String");
        sql.Should().Contain("AFTER id");
    }

    // ─────────────────────────────────── ALTER DROP COLUMN ───────────────────────────────────

    [Fact]
    public void AlterTable_DropColumn_Idempotent_EmitsIfExists()
    {
        var node = new AlterTableNode("db", "t",
            [new DropColumnAction("name")]);

        _idempotent.Render(node).Should().Contain("DROP COLUMN IF EXISTS name");
    }

    [Fact]
    public void AlterTable_DropColumn_DefaultMode_OmitsIfExists()
    {
        var node = new AlterTableNode("db", "t",
            [new DropColumnAction("name")]);

        var sql = _default.Render(node);
        sql.Should().Contain("DROP COLUMN name");
        sql.Should().NotContain("IF EXISTS");
    }

    // ─────────────────────────────────── ALTER ADD INDEX ───────────────────────────────────

    [Fact]
    public void AlterTable_AddIndex_Idempotent_EmitsIfNotExists()
    {
        var node = new AlterTableNode("db", "t",
            [new AddIndexAction(new SkippingIndexDef("idx_country", "country", "bloom_filter(0.01)", 4))]);

        var sql = _idempotent.Render(node);
        sql.Should().Contain("ADD INDEX IF NOT EXISTS idx_country country TYPE bloom_filter(0.01) GRANULARITY 4");
    }

    [Fact]
    public void AlterTable_DropIndex_Idempotent_EmitsIfExists()
    {
        var node = new AlterTableNode("db", "t",
            [new DropIndexAction("idx_country")]);

        _idempotent.Render(node).Should().Contain("DROP INDEX IF EXISTS idx_country");
    }

    // ────────────────────────────── ALTER ADD/DROP PROJECTION ──────────────────────────────

    [Fact]
    public void AlterTable_AddProjection_Idempotent_EmitsIfNotExists()
    {
        var node = new AlterTableNode("db", "t",
            [new AddProjectionAction(new ProjectionDef("p_status", "SELECT * ORDER BY status"))]);

        _idempotent.Render(node).Should()
            .Contain("ADD PROJECTION IF NOT EXISTS p_status (SELECT * ORDER BY status)");
    }

    [Fact]
    public void AlterTable_DropProjection_Idempotent_EmitsIfExists()
    {
        var node = new AlterTableNode("db", "t",
            [new DropProjectionAction("p_status")]);

        _idempotent.Render(node).Should().Contain("DROP PROJECTION IF EXISTS p_status");
    }

    // ─────────────────────── State-convergent actions: NO IF clause added ───────────────────────

    [Fact]
    public void AlterTable_ModifyColumn_Idempotent_DoesNotInjectIfClause()
    {
        // MODIFY COLUMN is state-convergent: re-running it produces the same DB state.
        // ClickHouse has no IF EXISTS form for it and we shouldn't fabricate one.
        var node = new AlterTableNode("db", "t",
            [new ModifyColumnAction(new ColumnDefNode("name", new ChString()))]);

        var sql = _idempotent.Render(node);
        sql.Should().Contain("MODIFY COLUMN name String");
        sql.Should().NotContain("IF EXISTS");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    [Fact]
    public void AlterTable_ModifyOrderBy_Idempotent_Unchanged()
    {
        var node = new AlterTableNode("db", "t",
            [new ModifyOrderByAction(["a", "b"])]);

        var sql = _idempotent.Render(node);
        sql.Should().Contain("MODIFY ORDER BY (a, b)");
        sql.Should().NotContain("IF EXISTS");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    [Fact]
    public void AlterTable_ModifySetting_Idempotent_Unchanged()
    {
        var node = new AlterTableNode("db", "t",
            [new ModifySettingAction("merge_with_ttl_timeout", "86400")]);

        var sql = _idempotent.Render(node);
        sql.Should().Contain("MODIFY SETTING merge_with_ttl_timeout = 86400");
        sql.Should().NotContain("IF EXISTS");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    [Fact]
    public void AlterTable_RenameColumn_Idempotent_NoIfClause()
    {
        // ClickHouse has no IF EXISTS form for RENAME COLUMN. The stepwise runner relies on
        // the per-step record (and AlreadyAppliedDetector as backup) to skip an applied rename.
        var node = new AlterTableNode("db", "t",
            [new RenameColumnAction("old_name", "new_name")]);

        var sql = _idempotent.Render(node);
        sql.Should().Contain("RENAME COLUMN old_name TO new_name");
        sql.Should().NotContain("IF EXISTS");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    // ──────────────────────── Node-level IF flag still honoured in default mode ────────────────────────

    [Fact]
    public void CreateTable_NodeFlagTrue_DefaultMode_StillEmits()
    {
        // Pre-existing behaviour: when DdlCompiler sets the node flag, the default renderer
        // already emits the keyword. The new option must not break this.
        var node = new CreateTableNode(
            Database: "db", Table: "t",
            Columns: [new ColumnDefNode("id", new ChUInt64())],
            Engine: new EngineClause("MergeTree", OrderBy: ["id"]),
            IfNotExists: true);

        _default.Render(node).Should().Contain("CREATE TABLE IF NOT EXISTS db.t");
    }

    // ─────────────── Additional state-convergent action coverage (Phase 6 gap-fill) ───────────────

    [Fact]
    public void AlterTable_ModifyTtl_Idempotent_NoIfClause()
    {
        var node = new AlterTableNode("db", "t",
            [new ModifyTtlAction([new TtlClause("created_at + INTERVAL 30 DAY")])]);

        var sql = _idempotent.Render(node);
        sql.Should().Contain("MODIFY TTL created_at + INTERVAL 30 DAY");
        sql.Should().NotContain("IF EXISTS");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    [Fact]
    public void AlterTable_ResetSetting_Idempotent_NoIfClause()
    {
        var node = new AlterTableNode("db", "t",
            [new ResetSettingAction("merge_with_ttl_timeout")]);

        var sql = _idempotent.Render(node);
        sql.Should().Contain("RESET SETTING merge_with_ttl_timeout");
        sql.Should().NotContain("IF EXISTS");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    [Fact]
    public void AlterTable_CommentColumn_Idempotent_NoIfClause()
    {
        var node = new AlterTableNode("db", "t",
            [new CommentColumnAction("name", "user's display name")]);

        var sql = _idempotent.Render(node);
        sql.Should().Contain("COMMENT COLUMN");
        sql.Should().Contain("name");
        sql.Should().NotContain("IF EXISTS");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    [Fact]
    public void AlterTable_CommentTable_Idempotent_NoIfClause()
    {
        var node = new AlterTableNode("db", "t",
            [new CommentTableAction("primary event store")]);

        var sql = _idempotent.Render(node);
        sql.Should().Contain("MODIFY COMMENT");
        sql.Should().Contain("primary event store");
        sql.Should().NotContain("IF EXISTS");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    [Fact]
    public void AlterMaterializedViewQuery_Idempotent_RendersUnchanged()
    {
        // MODIFY QUERY has no IF form in ClickHouse — idempotent mode must leave it alone.
        var node = new AlterMaterializedViewQueryNode("db", "mv", "SELECT 1");

        var sql = _idempotent.Render(node);
        sql.Should().Contain("MODIFY QUERY");
        sql.Should().NotContain("IF EXISTS");
        sql.Should().NotContain("IF NOT EXISTS");
    }

    [Fact]
    public void RawSqlNode_Idempotent_RendersOpaqueSql()
    {
        // Raw SQL is passed through verbatim; idempotent mode must not mutate it.
        var node = new RawSqlNode("OPTIMIZE TABLE events FINAL");

        _idempotent.Render(node).Should().Be("OPTIMIZE TABLE events FINAL");
    }
}
