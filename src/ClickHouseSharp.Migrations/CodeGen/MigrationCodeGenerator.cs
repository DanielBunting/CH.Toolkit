using System.Text;
using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;
using ClickHouseSharp.Migrations.Diff;
using ClickHouseSharp.Migrations.Engine;

namespace ClickHouseSharp.Migrations.CodeGen;

internal class MigrationCodeGenerator
{
    public GeneratedMigrationSet GenerateMigrationSet(
        string baseName,
        string baseTimestamp,
        IReadOnlyList<SchemaOperation> operations,
        DdlOptions ddlOptions)
    {
        var migrations = new List<GeneratedMigration>();
        var combinedSqlSb = new StringBuilder();
        combinedSqlSb.AppendLine("-- SQL Preview (for review only)");
        combinedSqlSb.AppendLine($"-- Generated: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
        combinedSqlSb.AppendLine("-- WARNING: This file is for review only. The C# migration class is the source of truth.");
        combinedSqlSb.AppendLine();

        var compiler = new DdlCompiler(ddlOptions);
        var renderer = new ClickHouseSqlRenderer();

        for (var i = 0; i < operations.Count; i++)
        {
            var op = operations[i];
            var step = i + 1;
            var stepId = $"{baseTimestamp}_{step:D3}";
            var description = DescribeOperation(op);
            var stepName = $"{baseName}_{description}";
            var fileName = $"{stepId}_{description}.cs";

            var csharpSource = GenerateCSharp(stepName, stepId, [op]);

            var nodes = CompileOperation(op, compiler, "default");
            var sqlSb = new StringBuilder();
            sqlSb.AppendLine($"-- Step {step}: {description}");
            foreach (var node in nodes)
            {
                var rendered = renderer.Render(node) + ";";
                sqlSb.AppendLine(rendered);
                combinedSqlSb.AppendLine(rendered);
            }
            sqlSb.AppendLine();
            combinedSqlSb.AppendLine();

            migrations.Add(new GeneratedMigration(csharpSource, sqlSb.ToString(), stepId, stepName, fileName));
        }

        return new GeneratedMigrationSet(migrations, combinedSqlSb.ToString());
    }

    internal static string DescribeOperation(SchemaOperation op) => op switch
    {
        CreateTableOp create => $"Create{NamingConventions.PascalCase(create.Table.Name)}Table",
        DropTableOp drop => $"Drop{NamingConventions.PascalCase(drop.TableName)}Table",
        AddColumnOp add => $"AddColumn{NamingConventions.PascalCase(add.Column.Name)}",
        DropColumnOp drop => $"DropColumn{NamingConventions.PascalCase(drop.ColumnName)}",
        AlterColumnOp alter => $"AlterColumn{NamingConventions.PascalCase(alter.NewColumn.Name)}",
        RenameColumnOp rename => $"RenameColumn{NamingConventions.PascalCase(rename.OldName)}To{NamingConventions.PascalCase(rename.NewName)}",
        AddIndexOp addIdx => $"AddIndex{NamingConventions.PascalCase(addIdx.Index.Name)}",
        DropIndexOp dropIdx => $"DropIndex{NamingConventions.PascalCase(dropIdx.IndexName)}",
        AddProjectionOp addProj => $"AddProjection{NamingConventions.PascalCase(addProj.Projection.Name)}",
        DropProjectionOp dropProj => $"DropProjection{NamingConventions.PascalCase(dropProj.ProjectionName)}",
        ModifyOrderByOp modOrder => $"ModifyOrderBy{NamingConventions.PascalCase(modOrder.TableName)}",
        ModifyTtlOp modTtl => $"ModifyTtl{NamingConventions.PascalCase(modTtl.TableName)}",
        ModifySettingOp modSetting => $"ModifySetting{NamingConventions.PascalCase(modSetting.Key)}",
        ResetSettingOp r => $"ResetSetting{NamingConventions.PascalCase(r.Key)}",
        ModifyTableCommentOp modComment => $"ModifyComment{NamingConventions.PascalCase(modComment.TableName)}",
        ModifyColumnCommentOp modColComment => $"ModifyColumnComment{NamingConventions.PascalCase(modColComment.ColumnName)}",
        CreateMaterializedViewOp createMv => $"Create{NamingConventions.PascalCase(createMv.View.Name)}MaterializedView",
        DropMaterializedViewOp dropMv => $"Drop{NamingConventions.PascalCase(dropMv.ViewName)}MaterializedView",
        AlterMaterializedViewOp alterMv => $"Alter{NamingConventions.PascalCase(alterMv.ViewName)}MaterializedView",
        CreateDictionaryOp createDict => $"Create{NamingConventions.PascalCase(createDict.Dictionary.Name)}Dictionary",
        DropDictionaryOp dropDict => $"Drop{NamingConventions.PascalCase(dropDict.DictionaryName)}Dictionary",
        RawSqlOp => "RawSql",
        _ => "Unknown"
    };

    public string GenerateCSharp(
        string migrationName,
        string migrationId,
        IReadOnlyList<SchemaOperation> operations)
    {
        var sb = new StringBuilder();
        sb.AppendLine("using ClickHouseSharp.Migrations;");
        sb.AppendLine();
        sb.AppendLine($"public class {SanitizeName(migrationName)}_{migrationId} : MigrationBase");
        sb.AppendLine("{");
        sb.AppendLine($"    public override string Id => \"{migrationId}\";");
        sb.AppendLine($"    public override string Name => \"{migrationName}\";");
        sb.AppendLine();

        // Up method
        sb.AppendLine("    public override void Up(MigrationBuilder builder)");
        sb.AppendLine("    {");
        GenerateUpBody(sb, operations);
        sb.AppendLine("    }");
        sb.AppendLine();

        // Down method
        sb.AppendLine("    public override void Down(MigrationBuilder builder)");
        sb.AppendLine("    {");
        GenerateDownBody(sb, operations);
        sb.AppendLine("    }");

        sb.AppendLine("}");
        return sb.ToString();
    }

    public string GenerateSqlPreview(
        IReadOnlyList<SchemaOperation> operations,
        DdlOptions ddlOptions)
    {
        var compiler = new DdlCompiler(ddlOptions);
        var renderer = new ClickHouseSqlRenderer();
        var sb = new StringBuilder();

        sb.AppendLine("-- SQL Preview (for review only)");
        sb.AppendLine($"-- Generated: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
        sb.AppendLine("-- WARNING: This file is for review only. The C# migration class is the source of truth.");
        sb.AppendLine();

        foreach (var op in operations)
        {
            var nodes = CompileOperation(op, compiler, "default");
            foreach (var node in nodes)
            {
                sb.AppendLine(renderer.Render(node) + ";");
                sb.AppendLine();
            }
        }

        return sb.ToString();
    }

    private static void GenerateUpBody(StringBuilder sb, IReadOnlyList<SchemaOperation> operations)
    {
        foreach (var op in operations)
        {
            switch (op)
            {
                case CreateTableOp create:
                    GenerateCreateTable(sb, create);
                    break;
                case DropTableOp drop:
                    sb.AppendLine($"        builder.DropTable(\"{drop.TableName}\");");
                    break;
                case AddColumnOp add:
                    sb.AppendLine($"        builder.AddColumn(\"{add.TableName}\", \"{add.Column.Name}\", \"{add.Column.Type.ToSql()}\");");
                    break;
                case DropColumnOp drop:
                    sb.AppendLine($"        builder.DropColumn(\"{drop.TableName}\", \"{drop.ColumnName}\");");
                    break;
                case AlterColumnOp alter:
                    sb.AppendLine($"        builder.AlterColumn(\"{alter.TableName}\", \"{alter.NewColumn.Name}\", \"{alter.NewColumn.Type.ToSql()}\");");
                    break;
                case RenameColumnOp rename:
                    sb.AppendLine($"        builder.RenameColumn(\"{rename.TableName}\", \"{rename.OldName}\", \"{rename.NewName}\");");
                    break;
                case AddIndexOp addIdx:
                    sb.AppendLine($"        builder.AddIndex(\"{addIdx.TableName}\", \"{addIdx.Index.Name}\", \"{addIdx.Index.Expression}\", \"{addIdx.Index.Type}\", {addIdx.Index.Granularity});");
                    break;
                case DropIndexOp dropIdx:
                    sb.AppendLine($"        builder.DropIndex(\"{dropIdx.TableName}\", \"{dropIdx.IndexName}\");");
                    break;
                case AddProjectionOp addProj:
                    sb.AppendLine($"        builder.AddProjection(\"{addProj.TableName}\", \"{addProj.Projection.Name}\", \"{EscapeString(addProj.Projection.SelectQuery)}\");");
                    break;
                case DropProjectionOp dropProj:
                    sb.AppendLine($"        builder.DropProjection(\"{dropProj.TableName}\", \"{dropProj.ProjectionName}\");");
                    break;
                case CreateMaterializedViewOp createMv:
                    GenerateCreateMaterializedView(sb, createMv);
                    break;
                case DropMaterializedViewOp dropMv:
                    sb.AppendLine($"        builder.DropMaterializedView(\"{dropMv.ViewName}\");");
                    break;
                case AlterMaterializedViewOp alterMv:
                    GenerateCreateMaterializedView(sb, new CreateMaterializedViewOp(alterMv.NewView));
                    break;
                case CreateDictionaryOp createDict:
                    GenerateCreateDictionary(sb, createDict);
                    break;
                case DropDictionaryOp dropDict:
                    sb.AppendLine($"        builder.DropDictionary(\"{dropDict.DictionaryName}\");");
                    break;
                case RawSqlOp raw:
                    sb.AppendLine($"        builder.Sql(\"{EscapeString(raw.Sql)}\");");
                    break;
            }
        }
    }

    private static void GenerateDownBody(StringBuilder sb, IReadOnlyList<SchemaOperation> operations)
    {
        // Reverse operations for down migration
        for (var i = operations.Count - 1; i >= 0; i--)
        {
            switch (operations[i])
            {
                case CreateTableOp create:
                    sb.AppendLine($"        builder.DropTable(\"{create.Table.Name}\");");
                    break;
                case DropTableOp:
                    sb.AppendLine("        // TODO: Recreate dropped table");
                    break;
                case AddColumnOp add:
                    sb.AppendLine($"        builder.DropColumn(\"{add.TableName}\", \"{add.Column.Name}\");");
                    break;
                case DropColumnOp drop:
                    sb.AppendLine($"        // TODO: Re-add column '{drop.ColumnName}' to '{drop.TableName}'");
                    break;
                case AlterColumnOp alter:
                    sb.AppendLine($"        builder.AlterColumn(\"{alter.TableName}\", \"{alter.OldColumn.Name}\", \"{alter.OldColumn.Type.ToSql()}\");");
                    break;
                case RenameColumnOp rename:
                    sb.AppendLine($"        builder.RenameColumn(\"{rename.TableName}\", \"{rename.NewName}\", \"{rename.OldName}\");");
                    break;
                case AddIndexOp addIdx:
                    sb.AppendLine($"        builder.DropIndex(\"{addIdx.TableName}\", \"{addIdx.Index.Name}\");");
                    break;
                case DropIndexOp:
                    sb.AppendLine("        // TODO: Re-add dropped index");
                    break;
                case AddProjectionOp addProj:
                    sb.AppendLine($"        builder.DropProjection(\"{addProj.TableName}\", \"{addProj.Projection.Name}\");");
                    break;
                case DropProjectionOp:
                    sb.AppendLine("        // TODO: Re-add dropped projection");
                    break;
                case CreateMaterializedViewOp createMv:
                    sb.AppendLine($"        builder.DropMaterializedView(\"{createMv.View.Name}\");");
                    break;
                case DropMaterializedViewOp:
                    sb.AppendLine("        // TODO: Recreate dropped materialized view");
                    break;
                case AlterMaterializedViewOp alterMv:
                    GenerateCreateMaterializedView(sb, new CreateMaterializedViewOp(alterMv.OldView));
                    break;
                case CreateDictionaryOp createDict:
                    sb.AppendLine($"        builder.DropDictionary(\"{createDict.Dictionary.Name}\");");
                    break;
                case DropDictionaryOp:
                    sb.AppendLine("        // TODO: Recreate dropped dictionary");
                    break;
            }
        }
    }

    private static void GenerateCreateTable(StringBuilder sb, CreateTableOp create)
    {
        var table = create.Table;
        sb.AppendLine($"        builder.CreateTable(\"{table.Name}\", table => table");

        foreach (var col in table.Columns)
            sb.AppendLine($"            .Column(\"{col.Name}\", \"{col.Type.ToSql()}\")");

        EmitMigrationEngine(sb, table.Engine);

        var isMergeTree = EngineNames.IsMergeTreeFamily(table.Engine.EngineName)
            || EngineNames.IsReplicatedMergeTree(table.Engine.EngineName);

        if (isMergeTree && table.Engine.OrderBy.Count > 0)
            sb.AppendLine($"            .OrderBy({string.Join(", ", table.Engine.OrderBy.Select(o => $"\"{o}\""))})");

        if (table.Engine.PartitionBy is { Count: > 0 })
            sb.AppendLine($"            .PartitionBy({string.Join(", ", table.Engine.PartitionBy.Select(p => $"\"{p}\""))})");

        if (table.Engine.Settings is { Count: > 0 })
        {
            foreach (var (key, value) in table.Engine.Settings)
                sb.AppendLine($"            .Setting(\"{EscapeString(key)}\", \"{EscapeString(value)}\")");
        }

        sb.AppendLine("        );");
    }

    private static void EmitMigrationEngine(StringBuilder sb, EngineSchema engine)
    {
        var knownNoArgMethods = new HashSet<string>
        {
            "MergeTree", "AggregatingMergeTree",
            "Log", "StripeLog", "TinyLog",
            "Memory", "Null"
        };

        var knownWithStringArgs = new HashSet<string>
        {
            "ReplacingMergeTree", "SummingMergeTree",
            "CollapsingMergeTree", "VersionedCollapsingMergeTree",
            "GraphiteMergeTree"
        };

        // Handle Replicated MergeTree engines
        if (EngineNames.IsReplicatedMergeTree(engine.EngineName))
        {
            var baseEngine = EngineNames.GetBaseMergeTreeEngine(engine.EngineName);
            var zooPath = engine.EngineArgs is { Count: > 0 } ? engine.EngineArgs[0] : "/clickhouse/tables/{shard}/{database}/{table}";
            var replicaName = engine.EngineArgs is { Count: > 1 } ? engine.EngineArgs[1] : "{replica}";
            var remainingArgs = engine.EngineArgs is { Count: > 2 }
                ? engine.EngineArgs.Skip(2).ToList()
                : null;

            // Emit as single .Replicated{Engine}() method call
            var replicatedArgs = $"\"{EscapeString(zooPath)}\", \"{EscapeString(replicaName)}\"";
            if (remainingArgs is { Count: > 0 } && knownWithStringArgs.Contains(baseEngine))
            {
                var extraArgs = string.Join(", ", remainingArgs.Select(a => $"\"{EscapeString(a)}\""));
                sb.AppendLine($"            .{engine.EngineName}({replicatedArgs}, {extraArgs})");
            }
            else
            {
                sb.AppendLine($"            .{engine.EngineName}({replicatedArgs})");
            }
            return;
        }

        // Handle Set engine
        if (engine.EngineName == "Set")
        {
            sb.AppendLine("            .SetEngine()");
            return;
        }

        if (knownNoArgMethods.Contains(engine.EngineName))
        {
            sb.AppendLine($"            .{engine.EngineName}()");
        }
        else if (knownWithStringArgs.Contains(engine.EngineName))
        {
            if (engine.EngineArgs is { Count: > 0 })
            {
                var args = string.Join(", ", engine.EngineArgs.Select(a => $"\"{EscapeString(a)}\""));
                sb.AppendLine($"            .{engine.EngineName}({args})");
            }
            else
            {
                sb.AppendLine($"            .{engine.EngineName}()");
            }
        }
        else
        {
            // Unknown engine — use structured Engine() overload if there are args, or fallback
            if (engine.EngineArgs is { Count: > 0 })
            {
                var args = string.Join(", ", engine.EngineArgs.Select(a => $"\"{EscapeString(a)}\""));
                sb.AppendLine($"            .Engine(\"{engine.EngineName}\", {args})");
            }
            else
            {
                sb.AppendLine($"            .Engine(\"{engine.EngineName}\")");
            }
        }
    }

    private static IReadOnlyList<SqlNode> CompileOperation(SchemaOperation op, DdlCompiler compiler, string database)
    {
        return op switch
        {
            CreateTableOp create => [compiler.CompileCreateTable(create.Table, database)],
            DropTableOp drop => [compiler.CompileDrop(database, drop.TableName)],
            AddColumnOp add => [compiler.CompileAlter(database, add.TableName,
                [new AddColumnAction(new ColumnDefNode(add.Column.Name, add.Column.Type, add.Column.Default, add.Column.Comment, add.Column.Codec))])],
            DropColumnOp drop => [compiler.CompileAlter(database, drop.TableName,
                [new DropColumnAction(drop.ColumnName)])],
            AlterColumnOp alter => [compiler.CompileAlter(database, alter.TableName,
                [new ModifyColumnAction(new ColumnDefNode(alter.NewColumn.Name, alter.NewColumn.Type))])],
            RenameColumnOp rename => [compiler.CompileAlter(database, rename.TableName,
                [new RenameColumnAction(rename.OldName, rename.NewName)])],
            AddIndexOp addIdx => [compiler.CompileAlter(database, addIdx.TableName,
                [new AddIndexAction(addIdx.Index)])],
            DropIndexOp dropIdx => [compiler.CompileAlter(database, dropIdx.TableName,
                [new DropIndexAction(dropIdx.IndexName)])],
            AddProjectionOp addProj => [compiler.CompileAlter(database, addProj.TableName,
                [new AddProjectionAction(addProj.Projection)])],
            DropProjectionOp dropProj => [compiler.CompileAlter(database, dropProj.TableName,
                [new DropProjectionAction(dropProj.ProjectionName)])],
            ModifyOrderByOp modOrder => [compiler.CompileAlter(database, modOrder.TableName,
                [new ModifyOrderByAction(modOrder.NewOrderBy)])],
            ModifyTtlOp modTtl => [compiler.CompileAlter(database, modTtl.TableName,
                [new ModifyTtlAction(modTtl.NewTtl)])],
            ModifySettingOp modSetting => [compiler.CompileAlter(database, modSetting.TableName,
                [new ModifySettingAction(modSetting.Key, modSetting.Value)])],
            ResetSettingOp resetSetting => [compiler.CompileAlter(database, resetSetting.TableName,
                [new ResetSettingAction(resetSetting.Key)])],
            CreateMaterializedViewOp createMv => [compiler.CompileCreateMaterializedView(createMv.View, database)],
            DropMaterializedViewOp dropMv => [compiler.CompileDropMaterializedView(database, dropMv.ViewName)],
            AlterMaterializedViewOp alterMv => SafetyPolicy.OnlySelectChanged(alterMv)
                ? [compiler.CompileAlterMaterializedViewQuery(database, alterMv.ViewName, alterMv.NewView.SelectQuery)]
                : [compiler.CompileDropMaterializedView(database, alterMv.ViewName),
                   compiler.CompileCreateMaterializedView(alterMv.NewView, database)],
            CreateDictionaryOp createDict => [compiler.CompileCreateDictionary(createDict.Dictionary, database)],
            DropDictionaryOp dropDict => [compiler.CompileDropDictionary(database, dropDict.DictionaryName)],
            RawSqlOp raw => [new RawSqlNode(raw.Sql)],
            _ => []
        };
    }

    private static void GenerateCreateDictionary(StringBuilder sb, CreateDictionaryOp createDict)
    {
        var dict = createDict.Dictionary;
        sb.AppendLine($"        builder.CreateDictionary(\"{dict.Name}\", d => d");

        foreach (var key in dict.PrimaryKeys)
            sb.AppendLine($"            .PrimaryKey(\"{key}\")");

        foreach (var attr in dict.Attributes)
            sb.AppendLine($"            .Attribute(\"{attr.Name}\", \"{attr.Type.ToSql()}\")");

        sb.AppendLine($"            .Source(\"{dict.Source.Type}\", new Dictionary<string, string> {{ {string.Join(", ", dict.Source.Settings.Select(kv => $"[\"{kv.Key}\"] = \"{kv.Value}\""))} }})");
        sb.AppendLine($"            .Layout(\"{dict.Layout.Type}\")");
        sb.AppendLine($"            .Lifetime({dict.Lifetime.Min}, {dict.Lifetime.Max})");

        if (dict.Comment is not null)
            sb.AppendLine($"            .Comment(\"{EscapeString(dict.Comment)}\")");

        sb.AppendLine("        );");
    }

    private static void GenerateCreateMaterializedView(StringBuilder sb, CreateMaterializedViewOp createMv)
    {
        var mv = createMv.View;
        sb.Append($"        builder.CreateMaterializedView(\"{mv.Name}\", \"{EscapeString(mv.SelectQuery)}\"");

        var hasConfig = mv.TargetTable is not null || mv.Engine is not null ||
                        mv.Comment is not null || mv.Populate;

        if (hasConfig)
        {
            sb.AppendLine(", mv => mv");
            if (mv.TargetTable is not null)
                sb.AppendLine($"            .ToTable(\"{mv.TargetTable}\")");
            if (mv.Engine is not null)
            {
                EmitMigrationMvEngine(sb, mv.Engine);
                if (mv.Engine.OrderBy.Count > 0)
                    sb.AppendLine($"            .OrderBy({string.Join(", ", mv.Engine.OrderBy.Select(o => $"\"{o}\""))})");
            }
            if (mv.Comment is not null)
                sb.AppendLine($"            .Comment(\"{EscapeString(mv.Comment)}\")");
            if (mv.Populate)
                sb.AppendLine("            .Populate()");
            sb.AppendLine("        );");
        }
        else
        {
            sb.AppendLine(");");
        }
    }

    private static void EmitMigrationMvEngine(StringBuilder sb, EngineSchema engine)
    {
        var knownNoArgEngines = new HashSet<string>
        {
            "MergeTree", "ReplacingMergeTree", "SummingMergeTree", "AggregatingMergeTree",
            "Memory", "Null"
        };

        // Handle Replicated MergeTree engines
        if (EngineNames.IsReplicatedMergeTree(engine.EngineName))
        {
            var zooPath = engine.EngineArgs is { Count: > 0 } ? engine.EngineArgs[0] : "/clickhouse/tables/{shard}/{database}/{table}";
            var replicaName = engine.EngineArgs is { Count: > 1 } ? engine.EngineArgs[1] : "{replica}";
            var remainingArgs = engine.EngineArgs is { Count: > 2 }
                ? engine.EngineArgs.Skip(2).ToList()
                : null;

            var replicatedArgs = $"\"{EscapeString(zooPath)}\", \"{EscapeString(replicaName)}\"";
            if (remainingArgs is { Count: > 0 })
            {
                var extraArgs = string.Join(", ", remainingArgs.Select(a => $"\"{EscapeString(a)}\""));
                sb.AppendLine($"            .{engine.EngineName}({replicatedArgs}, {extraArgs})");
            }
            else
            {
                sb.AppendLine($"            .{engine.EngineName}({replicatedArgs})");
            }
            return;
        }

        if (knownNoArgEngines.Contains(engine.EngineName) && (engine.EngineArgs is null || engine.EngineArgs.Count == 0))
        {
            sb.AppendLine($"            .{engine.EngineName}()");
        }
        else if (engine.EngineArgs is { Count: > 0 })
        {
            var args = string.Join(", ", engine.EngineArgs.Select(a => $"\"{EscapeString(a)}\""));
            sb.AppendLine($"            .Engine(\"{engine.EngineName}\", {args})");
        }
        else
        {
            sb.AppendLine($"            .Engine(\"{engine.EngineName}\")");
        }
    }

    private static string SanitizeName(string name) =>
        new string(name.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());

    private static string EscapeString(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
