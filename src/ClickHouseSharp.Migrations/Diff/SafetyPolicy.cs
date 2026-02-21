using ClickHouseSharp.Schema;

namespace ClickHouseSharp.Migrations.Diff;

public sealed record SafetyPolicy
{
    public static SafetyPolicy Default => new();

    public bool AllowDropTable { get; init; }
    public bool AllowDropColumn { get; init; }
    public bool AllowEngineChange { get; init; }
    public bool AllowTypeNarrowing { get; init; }
    public bool AllowDropMaterializedView { get; init; }
    public bool AllowDropDictionary { get; init; }
    public IReadOnlyList<ISafetyRule> CustomRules { get; init; } = [];

    public IReadOnlyList<BlockedOperation> Validate(IReadOnlyList<SchemaOperation> operations)
    {
        var blocked = new List<BlockedOperation>();

        foreach (var op in operations)
        {
            switch (op)
            {
                case DropTableOp drop when !AllowDropTable:
                    blocked.Add(new BlockedOperation(op,
                        $"DropTableOp on '{drop.TableName}' is blocked by safety policy. Set AllowDropTable = true to permit table drops."));
                    break;

                case DropColumnOp drop when !AllowDropColumn:
                    blocked.Add(new BlockedOperation(op,
                        $"DropColumnOp on '{drop.TableName}.{drop.ColumnName}' is blocked by safety policy. Set AllowDropColumn = true to permit column drops."));
                    break;

                case AlterColumnOp alter when !AllowTypeNarrowing && IsTypeNarrowing(alter):
                    blocked.Add(new BlockedOperation(op,
                        $"Type change from {alter.OldColumn.Type.ToSql()} to {alter.NewColumn.Type.ToSql()} on '{alter.TableName}.{alter.NewColumn.Name}' may lose data. Set AllowTypeNarrowing = true to permit."));
                    break;

                case DropMaterializedViewOp drop when !AllowDropMaterializedView:
                    blocked.Add(new BlockedOperation(op,
                        $"DropMaterializedViewOp on '{drop.ViewName}' is blocked by safety policy. Set AllowDropMaterializedView = true to permit."));
                    break;

                case AlterMaterializedViewOp alter when !AllowDropMaterializedView && !OnlySelectChanged(alter):
                    blocked.Add(new BlockedOperation(op,
                        $"Structural change to materialized view '{alter.ViewName}' requires DROP + CREATE. Set AllowDropMaterializedView = true to permit."));
                    break;

                case DropDictionaryOp drop when !AllowDropDictionary:
                    blocked.Add(new BlockedOperation(op,
                        $"DropDictionaryOp on '{drop.DictionaryName}' is blocked by safety policy. Set AllowDropDictionary = true to permit."));
                    break;
            }

            foreach (var rule in CustomRules)
                blocked.AddRange(rule.Evaluate(op));
        }

        return blocked;
    }

    private static bool IsTypeNarrowing(AlterColumnOp op)
    {
        var oldSql = op.OldColumn.Type.ToSql();
        var newSql = op.NewColumn.Type.ToSql();

        // Simple heuristic: check if going from larger to smaller numeric type
        var numericOrder = new Dictionary<string, int>
        {
            ["UInt8"] = 1, ["Int8"] = 1,
            ["UInt16"] = 2, ["Int16"] = 2,
            ["UInt32"] = 3, ["Int32"] = 3,
            ["UInt64"] = 4, ["Int64"] = 4,
            ["UInt128"] = 5, ["Int128"] = 5,
            ["UInt256"] = 6, ["Int256"] = 6,
            ["Float32"] = 7,
            ["Float64"] = 8
        };

        if (numericOrder.TryGetValue(oldSql, out var oldOrder) &&
            numericOrder.TryGetValue(newSql, out var newOrder))
        {
            return newOrder < oldOrder;
        }

        // String to FixedString is narrowing
        if (oldSql == "String" && newSql.StartsWith("FixedString"))
            return true;

        return false;
    }

    internal static bool OnlySelectChanged(AlterMaterializedViewOp op) =>
        op.OldView.TargetTable == op.NewView.TargetTable &&
        op.OldView.Engine == op.NewView.Engine &&
        op.OldView.Populate == op.NewView.Populate &&
        ColumnsListEqual(op.OldView.Columns, op.NewView.Columns);

    private static bool ColumnsListEqual(IReadOnlyList<ColumnSchema>? a, IReadOnlyList<ColumnSchema>? b)
    {
        if (a is null && b is null) return true;
        if (a is null || b is null) return false;
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }
}

public sealed record BlockedOperation(SchemaOperation Operation, string Reason);
