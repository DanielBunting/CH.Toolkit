using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;
using ClickHouseSharp.Migrations.Diff;
using FluentAssertions;

namespace ClickHouseSharp.Migrations.Tests.Diff;

public class SafetyPolicyTests
{
    [Fact]
    public void Default_BlocksDropTable()
    {
        var policy = SafetyPolicy.Default;
        var ops = new SchemaOperation[] { new DropTableOp("t") };

        var blocked = policy.Validate(ops);

        blocked.Should().HaveCount(1);
        blocked[0].Reason.Should().Contain("AllowDropTable");
    }

    [Fact]
    public void Default_BlocksDropColumn()
    {
        var policy = SafetyPolicy.Default;
        var ops = new SchemaOperation[] { new DropColumnOp("t", "col") };

        var blocked = policy.Validate(ops);

        blocked.Should().HaveCount(1);
        blocked[0].Reason.Should().Contain("AllowDropColumn");
    }

    [Fact]
    public void Default_BlocksTypeNarrowing()
    {
        var policy = SafetyPolicy.Default;
        var ops = new SchemaOperation[]
        {
            new AlterColumnOp("t",
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("id", new ChUInt32()))
        };

        var blocked = policy.Validate(ops);

        blocked.Should().HaveCount(1);
        blocked[0].Reason.Should().Contain("AllowTypeNarrowing");
    }

    [Fact]
    public void AllowDropTable_PermitsDropTable()
    {
        var policy = SafetyPolicy.Default with { AllowDropTable = true };
        var ops = new SchemaOperation[] { new DropTableOp("t") };

        policy.Validate(ops).Should().BeEmpty();
    }

    [Fact]
    public void AllowDropColumn_PermitsDropColumn()
    {
        var policy = SafetyPolicy.Default with { AllowDropColumn = true };
        var ops = new SchemaOperation[] { new DropColumnOp("t", "col") };

        policy.Validate(ops).Should().BeEmpty();
    }

    [Fact]
    public void AllowTypeNarrowing_PermitsNarrowing()
    {
        var policy = SafetyPolicy.Default with { AllowTypeNarrowing = true };
        var ops = new SchemaOperation[]
        {
            new AlterColumnOp("t",
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("id", new ChUInt32()))
        };

        policy.Validate(ops).Should().BeEmpty();
    }

    [Fact]
    public void Default_AllowsCreateTable()
    {
        var policy = SafetyPolicy.Default;
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema("t",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("MergeTree", OrderBy: ["id"])))
        };

        policy.Validate(ops).Should().BeEmpty();
    }

    [Fact]
    public void Default_AllowsAddColumn()
    {
        var policy = SafetyPolicy.Default;
        var ops = new SchemaOperation[]
        {
            new AddColumnOp("t", new ColumnSchema("name", new ChString()))
        };

        policy.Validate(ops).Should().BeEmpty();
    }

    [Fact]
    public void Default_AllowsTypeWidening()
    {
        var policy = SafetyPolicy.Default;
        var ops = new SchemaOperation[]
        {
            new AlterColumnOp("t",
                new ColumnSchema("id", new ChUInt32()),
                new ColumnSchema("id", new ChUInt64()))
        };

        policy.Validate(ops).Should().BeEmpty();
    }

    [Fact]
    public void Default_AllowsAddIndex()
    {
        var policy = SafetyPolicy.Default;
        var ops = new SchemaOperation[]
        {
            new AddIndexOp("t", new SkippingIndexDef("idx", "col", "minmax", 3))
        };

        policy.Validate(ops).Should().BeEmpty();
    }

    [Fact]
    public void Default_BlocksStringToFixedString()
    {
        var policy = SafetyPolicy.Default;
        var ops = new SchemaOperation[]
        {
            new AlterColumnOp("t",
                new ColumnSchema("name", new ChString()),
                new ColumnSchema("name", new ChFixedString(10)))
        };

        policy.Validate(ops).Should().HaveCount(1);
    }

    // --- Materialized View tests ---

    [Fact]
    public void Default_BlocksDropMaterializedView()
    {
        var policy = SafetyPolicy.Default;
        var ops = new SchemaOperation[] { new DropMaterializedViewOp("mv1") };

        var blocked = policy.Validate(ops);

        blocked.Should().HaveCount(1);
        blocked[0].Reason.Should().Contain("AllowDropMaterializedView");
    }

    [Fact]
    public void AllowDropMaterializedView_PermitsDropMv()
    {
        var policy = SafetyPolicy.Default with { AllowDropMaterializedView = true };
        var ops = new SchemaOperation[] { new DropMaterializedViewOp("mv1") };

        policy.Validate(ops).Should().BeEmpty();
    }

    [Fact]
    public void Default_AllowsCreateMaterializedView()
    {
        var policy = SafetyPolicy.Default;
        var ops = new SchemaOperation[]
        {
            new CreateMaterializedViewOp(new MaterializedViewSchema("mv1", "SELECT 1", TargetTable: "t1"))
        };

        policy.Validate(ops).Should().BeEmpty();
    }

    [Fact]
    public void Default_AllowsAlterMvSelectOnly()
    {
        var policy = SafetyPolicy.Default;
        var oldMv = new MaterializedViewSchema("mv1", "SELECT 1", TargetTable: "t1");
        var newMv = new MaterializedViewSchema("mv1", "SELECT 2", TargetTable: "t1");
        var ops = new SchemaOperation[] { new AlterMaterializedViewOp("mv1", oldMv, newMv) };

        policy.Validate(ops).Should().BeEmpty();
    }

    [Fact]
    public void Default_BlocksStructuralAlterMv()
    {
        var policy = SafetyPolicy.Default;
        var oldMv = new MaterializedViewSchema("mv1", "SELECT 1", TargetTable: "t1");
        var newMv = new MaterializedViewSchema("mv1", "SELECT 1", TargetTable: "t2");
        var ops = new SchemaOperation[] { new AlterMaterializedViewOp("mv1", oldMv, newMv) };

        var blocked = policy.Validate(ops);
        blocked.Should().HaveCount(1);
        blocked[0].Reason.Should().Contain("AllowDropMaterializedView");
    }

    // --- Dictionary tests ---

    [Fact]
    public void Default_BlocksDropDictionary()
    {
        var policy = SafetyPolicy.Default;
        var ops = new SchemaOperation[] { new DropDictionaryOp("dict1") };

        var blocked = policy.Validate(ops);

        blocked.Should().HaveCount(1);
        blocked[0].Reason.Should().Contain("AllowDropDictionary");
    }

    [Fact]
    public void AllowDropDictionary_PermitsDropDictionary()
    {
        var policy = SafetyPolicy.Default with { AllowDropDictionary = true };
        var ops = new SchemaOperation[] { new DropDictionaryOp("dict1") };

        policy.Validate(ops).Should().BeEmpty();
    }
}
