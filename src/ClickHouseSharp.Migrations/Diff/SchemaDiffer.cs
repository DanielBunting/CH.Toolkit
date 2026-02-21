using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;

namespace ClickHouseSharp.Migrations.Diff;

public class SchemaDiffer
{
    public Func<ColumnSchema, ColumnSchema, bool>? ColumnsEqualOverride { get; init; }

    public IReadOnlyList<SchemaOperation> Diff(DatabaseSchema desired, DatabaseSchema current)
    {
        var createOps = new List<SchemaOperation>();
        var addColumnOps = new List<SchemaOperation>();
        var alterColumnOps = new List<SchemaOperation>();
        var addIndexOps = new List<SchemaOperation>();
        var addProjectionOps = new List<SchemaOperation>();
        var modifyOps = new List<SchemaOperation>();
        var dropProjectionOps = new List<SchemaOperation>();
        var dropIndexOps = new List<SchemaOperation>();
        var dropColumnOps = new List<SchemaOperation>();
        var dropTableOps = new List<SchemaOperation>();

        var dropMvOps = new List<SchemaOperation>();
        var createMvOps = new List<SchemaOperation>();
        var alterMvOps = new List<SchemaOperation>();

        var dropDictOps = new List<SchemaOperation>();
        var createDictOps = new List<SchemaOperation>();

        var currentTables = current.Tables.ToDictionary(t => t.Name);
        var desiredTables = desired.Tables.ToDictionary(t => t.Name);

        // New tables
        foreach (var table in desired.Tables)
        {
            if (!currentTables.ContainsKey(table.Name))
            {
                createOps.Add(new CreateTableOp(table));
                continue;
            }

            var currentTable = currentTables[table.Name];
            DiffTable(table, currentTable, addColumnOps, alterColumnOps,
                addIndexOps, addProjectionOps, modifyOps,
                dropProjectionOps, dropIndexOps, dropColumnOps);
        }

        // Dropped tables
        foreach (var table in current.Tables)
        {
            if (!desiredTables.ContainsKey(table.Name))
                dropTableOps.Add(new DropTableOp(table.Name));
        }

        // Materialized views
        DiffMaterializedViews(desired, current, createMvOps, dropMvOps, alterMvOps);

        // Dictionaries
        DiffDictionaries(desired, current, createDictOps, dropDictOps);

        // Ordered: drop dicts, drop MVs, create tables, add cols, alter cols, add indexes, add projections,
        // modify order/ttl/settings, drop projections, drop indexes, drop cols, drop tables,
        // create MVs, alter MVs, create dicts
        var result = new List<SchemaOperation>();
        result.AddRange(dropDictOps);
        result.AddRange(dropMvOps);
        result.AddRange(createOps);
        result.AddRange(addColumnOps);
        result.AddRange(alterColumnOps);
        result.AddRange(addIndexOps);
        result.AddRange(addProjectionOps);
        result.AddRange(modifyOps);
        result.AddRange(dropProjectionOps);
        result.AddRange(dropIndexOps);
        result.AddRange(dropColumnOps);
        result.AddRange(dropTableOps);
        result.AddRange(createMvOps);
        result.AddRange(alterMvOps);
        result.AddRange(createDictOps);
        return result;
    }

    private static void DiffMaterializedViews(
        DatabaseSchema desired, DatabaseSchema current,
        List<SchemaOperation> createOps, List<SchemaOperation> dropOps,
        List<SchemaOperation> alterOps)
    {
        var currentMvs = current.MaterializedViews.ToDictionary(mv => mv.Name);
        var desiredMvs = desired.MaterializedViews.ToDictionary(mv => mv.Name);

        foreach (var mv in desired.MaterializedViews)
        {
            if (!currentMvs.ContainsKey(mv.Name))
            {
                createOps.Add(new CreateMaterializedViewOp(mv));
            }
            else
            {
                var currentMv = currentMvs[mv.Name];
                if (!MaterializedViewsEqual(mv, currentMv))
                {
                    alterOps.Add(new AlterMaterializedViewOp(mv.Name, currentMv, mv));
                }
            }
        }

        foreach (var mv in current.MaterializedViews)
        {
            if (!desiredMvs.ContainsKey(mv.Name))
                dropOps.Add(new DropMaterializedViewOp(mv.Name));
        }
    }

    internal static bool MaterializedViewsEqual(MaterializedViewSchema a, MaterializedViewSchema b) =>
        NormalizeSelectQuery(a.SelectQuery) == NormalizeSelectQuery(b.SelectQuery) &&
        a.TargetTable == b.TargetTable &&
        a.Comment == b.Comment &&
        a.Engine == b.Engine &&
        a.Populate == b.Populate &&
        ColumnsListEqual(a.Columns, b.Columns);

    internal static string NormalizeSelectQuery(string query) =>
        System.Text.RegularExpressions.Regex.Replace(query.Trim(), @"\s+", " ").ToUpperInvariant();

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

    private void DiffTable(
        TableSchema desired, TableSchema current,
        List<SchemaOperation> addColumnOps, List<SchemaOperation> alterColumnOps,
        List<SchemaOperation> addIndexOps, List<SchemaOperation> addProjectionOps,
        List<SchemaOperation> modifyOps,
        List<SchemaOperation> dropProjectionOps, List<SchemaOperation> dropIndexOps,
        List<SchemaOperation> dropColumnOps)
    {
        DiffColumns(desired, current, addColumnOps, alterColumnOps, dropColumnOps, ColumnsEqualOverride);
        DiffIndexes(desired, current, addIndexOps, dropIndexOps);
        DiffProjections(desired, current, addProjectionOps, dropProjectionOps);
        DiffEngine(desired, current, modifyOps);
        DiffComments(desired, current, modifyOps);
    }

    private static void DiffColumns(
        TableSchema desired, TableSchema current,
        List<SchemaOperation> addOps, List<SchemaOperation> alterOps, List<SchemaOperation> dropOps,
        Func<ColumnSchema, ColumnSchema, bool>? columnsEqualOverride = null)
    {
        var currentCols = current.Columns.ToDictionary(c => c.Name);
        var desiredCols = desired.Columns.ToDictionary(c => c.Name);

        string? prevColumn = null;
        foreach (var col in desired.Columns)
        {
            if (!currentCols.ContainsKey(col.Name))
            {
                addOps.Add(new AddColumnOp(desired.Name, col, prevColumn));
            }
            else
            {
                var currentCol = currentCols[col.Name];
                var areEqual = columnsEqualOverride?.Invoke(col, currentCol) ?? ColumnsEqual(col, currentCol);
                if (!areEqual)
                {
                    // Check if just comment changed
                    if (OnlyCommentChanged(col, currentCol))
                    {
                        alterOps.Add(new ModifyColumnCommentOp(desired.Name, col.Name, col.Comment));
                    }
                    else
                    {
                        alterOps.Add(new AlterColumnOp(desired.Name, currentCol, col));
                    }
                }
            }
            prevColumn = col.Name;
        }

        foreach (var col in current.Columns)
        {
            if (!desiredCols.ContainsKey(col.Name))
                dropOps.Add(new DropColumnOp(desired.Name, col.Name));
        }
    }

    private static bool ColumnsEqual(ColumnSchema a, ColumnSchema b) =>
        a.Type == b.Type &&
        a.Default == b.Default &&
        a.Codec == b.Codec &&
        a.TtlExpression == b.TtlExpression &&
        a.Comment == b.Comment;

    private static bool OnlyCommentChanged(ColumnSchema desired, ColumnSchema current) =>
        desired.Type == current.Type &&
        desired.Default == current.Default &&
        desired.Codec == current.Codec &&
        desired.TtlExpression == current.TtlExpression &&
        desired.Comment != current.Comment;

    private static void DiffIndexes(
        TableSchema desired, TableSchema current,
        List<SchemaOperation> addOps, List<SchemaOperation> dropOps)
    {
        var currentIdxs = current.Indexes.ToDictionary(i => i.Name);
        var desiredIdxs = desired.Indexes.ToDictionary(i => i.Name);

        foreach (var idx in desired.Indexes)
        {
            if (!currentIdxs.ContainsKey(idx.Name))
                addOps.Add(new AddIndexOp(desired.Name, idx));
            else if (currentIdxs[idx.Name] != idx)
            {
                // Index definition changed: drop and recreate
                dropOps.Add(new DropIndexOp(desired.Name, idx.Name));
                addOps.Add(new AddIndexOp(desired.Name, idx));
            }
        }

        foreach (var idx in current.Indexes)
        {
            if (!desiredIdxs.ContainsKey(idx.Name))
                dropOps.Add(new DropIndexOp(desired.Name, idx.Name));
        }
    }

    private static void DiffProjections(
        TableSchema desired, TableSchema current,
        List<SchemaOperation> addOps, List<SchemaOperation> dropOps)
    {
        var currentProjs = current.Projections.ToDictionary(p => p.Name);
        var desiredProjs = desired.Projections.ToDictionary(p => p.Name);

        foreach (var proj in desired.Projections)
        {
            if (!currentProjs.ContainsKey(proj.Name))
                addOps.Add(new AddProjectionOp(desired.Name, proj));
            else if (currentProjs[proj.Name] != proj)
            {
                dropOps.Add(new DropProjectionOp(desired.Name, proj.Name));
                addOps.Add(new AddProjectionOp(desired.Name, proj));
            }
        }

        foreach (var proj in current.Projections)
        {
            if (!desiredProjs.ContainsKey(proj.Name))
                dropOps.Add(new DropProjectionOp(desired.Name, proj.Name));
        }
    }

    private static void DiffEngine(TableSchema desired, TableSchema current, List<SchemaOperation> modifyOps)
    {
        // Detect unsupported engine-level changes (require table rebuild)
        if (desired.Engine.EngineName != current.Engine.EngineName)
            modifyOps.Add(new UnsupportedEngineChangeOp(desired.Name, "EngineName", current.Engine.EngineName, desired.Engine.EngineName));

        if (!NullableListEqual(desired.Engine.EngineArgs, current.Engine.EngineArgs))
            modifyOps.Add(new UnsupportedEngineChangeOp(desired.Name, "EngineArgs",
                FormatList(current.Engine.EngineArgs), FormatList(desired.Engine.EngineArgs)));

        if (!NullableListEqual(desired.Engine.PartitionBy, current.Engine.PartitionBy))
            modifyOps.Add(new UnsupportedEngineChangeOp(desired.Name, "PartitionBy",
                FormatList(current.Engine.PartitionBy), FormatList(desired.Engine.PartitionBy)));

        if (desired.Engine.PrimaryKey != current.Engine.PrimaryKey)
            modifyOps.Add(new UnsupportedEngineChangeOp(desired.Name, "PrimaryKey", current.Engine.PrimaryKey, desired.Engine.PrimaryKey));

        if (desired.Engine.SampleBy != current.Engine.SampleBy)
            modifyOps.Add(new UnsupportedEngineChangeOp(desired.Name, "SampleBy", current.Engine.SampleBy, desired.Engine.SampleBy));

        // ORDER BY changes
        if (!desired.Engine.OrderBy.SequenceEqual(current.Engine.OrderBy))
            modifyOps.Add(new ModifyOrderByOp(desired.Name, desired.Engine.OrderBy));

        // TTL changes
        var desiredTtl = desired.Engine.Ttl ?? [];
        var currentTtl = current.Engine.Ttl ?? [];
        if (!desiredTtl.SequenceEqual(currentTtl))
            modifyOps.Add(new ModifyTtlOp(desired.Name, desired.Engine.Ttl ?? []));

        // Settings changes
        var desiredSettings = desired.Engine.Settings ?? new Dictionary<string, string>();
        var currentSettings = current.Engine.Settings ?? new Dictionary<string, string>();

        foreach (var (key, value) in desiredSettings)
        {
            if (!currentSettings.TryGetValue(key, out var currentValue) || currentValue != value)
                modifyOps.Add(new ModifySettingOp(desired.Name, key, value));
        }

        foreach (var key in currentSettings.Keys)
        {
            if (!desiredSettings.ContainsKey(key))
                modifyOps.Add(new ResetSettingOp(desired.Name, key));
        }
    }

    private static bool NullableListEqual(IReadOnlyList<string>? a, IReadOnlyList<string>? b)
    {
        if (a is null && b is null) return true;
        if (a is null || b is null) return false;
        return a.SequenceEqual(b);
    }

    private static string? FormatList(IReadOnlyList<string>? list) =>
        list is null ? null : string.Join(", ", list);

    private static void DiffComments(TableSchema desired, TableSchema current, List<SchemaOperation> modifyOps)
    {
        if (desired.Comment != current.Comment)
            modifyOps.Add(new ModifyTableCommentOp(desired.Name, desired.Comment));
    }

    private static void DiffDictionaries(
        DatabaseSchema desired, DatabaseSchema current,
        List<SchemaOperation> createOps, List<SchemaOperation> dropOps)
    {
        var currentDicts = current.Dictionaries.ToDictionary(d => d.Name);
        var desiredDicts = desired.Dictionaries.ToDictionary(d => d.Name);

        foreach (var dict in desired.Dictionaries)
        {
            if (!currentDicts.ContainsKey(dict.Name))
            {
                createOps.Add(new CreateDictionaryOp(dict));
            }
            else
            {
                var currentDict = currentDicts[dict.Name];
                if (dict != currentDict)
                {
                    // Changed dictionary: use CREATE OR REPLACE
                    createOps.Add(new CreateDictionaryOp(dict));
                }
            }
        }

        foreach (var dict in current.Dictionaries)
        {
            if (!desiredDicts.ContainsKey(dict.Name))
                dropOps.Add(new DropDictionaryOp(dict.Name));
        }
    }
}
