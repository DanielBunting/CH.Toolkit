using System.Text;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;

namespace ClickHouseSharp.Schema.CodeGen;

public sealed record ScaffoldOptions(
    string Namespace = "Generated",
    bool GenerateSchemaBuilder = false
);

public sealed record GeneratedFile(string FileName, string Content);

public sealed record ScaffoldResult(IReadOnlyList<GeneratedFile> Files);

public class ScaffoldGenerator
{
    public ScaffoldResult Generate(DatabaseSchema schema, ScaffoldOptions? options = null)
    {
        options ??= new ScaffoldOptions();
        var files = new List<GeneratedFile>();

        foreach (var table in schema.Tables)
        {
            var className = NamingConventions.PascalCase(table.Name);
            var sb = new StringBuilder();
            sb.AppendLine($"namespace {options.Namespace};");
            sb.AppendLine();
            sb.AppendLine($"public class {className}");
            sb.AppendLine("{");

            foreach (var col in table.Columns)
            {
                var propName = NamingConventions.PascalCase(col.Name);
                var clrTypeName = GetClrTypeName(col.Type);
                sb.AppendLine($"    public {clrTypeName} {propName} {{ get; set; }}");
            }

            sb.AppendLine("}");
            files.Add(new GeneratedFile($"{className}.cs", sb.ToString()));
        }

        if (options.GenerateSchemaBuilder)
        {
            var builderFile = GenerateSchemaBuilderConfig(schema, options.Namespace);
            files.Add(builderFile);
        }

        return new ScaffoldResult(files);
    }

    private static GeneratedFile GenerateSchemaBuilderConfig(DatabaseSchema schema, string ns)
    {
        var sb = new StringBuilder();
        sb.AppendLine("using ClickHouseSharp.Modeling;");
        sb.AppendLine();
        sb.AppendLine($"namespace {ns};");
        sb.AppendLine();
        sb.AppendLine("public static class SchemaBuilderConfiguration");
        sb.AppendLine("{");
        sb.AppendLine("    public static SchemaBuilder Configure()");
        sb.AppendLine("    {");
        sb.AppendLine("        var builder = new SchemaBuilder();");

        foreach (var table in schema.Tables)
        {
            sb.AppendLine();
            EmitTableConfig(sb, table);
        }

        foreach (var view in schema.MaterializedViews)
        {
            sb.AppendLine();
            EmitMaterializedView(sb, view);
        }

        foreach (var dict in schema.Dictionaries)
        {
            sb.AppendLine();
            EmitDictionary(sb, dict);
        }

        sb.AppendLine();
        sb.AppendLine("        return builder;");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        return new GeneratedFile("SchemaBuilderConfiguration.cs", sb.ToString());
    }

    private static void EmitTableConfig(StringBuilder sb, TableSchema table)
    {
        var className = NamingConventions.PascalCase(table.Name);
        sb.AppendLine($"        builder.Table<{className}>(\"{table.Name}\")");

        // Engine
        EmitEngine(sb, table.Engine);

        // MergeTree-specific clauses
        var isMergeTree = EngineNames.IsMergeTreeFamily(table.Engine.EngineName)
            || EngineNames.IsReplicatedMergeTree(table.Engine.EngineName);

        // OrderBy
        if (isMergeTree)
            EmitKeyExpression(sb, "OrderBy", table.Engine.OrderBy);

        // PartitionBy
        if (table.Engine.PartitionBy is { Count: > 0 })
            EmitKeyExpression(sb, "PartitionBy", table.Engine.PartitionBy);

        // PrimaryKey
        if (table.Engine.PrimaryKey is not null)
            EmitKeyExpression(sb, "PrimaryKey", [table.Engine.PrimaryKey]);

        // SampleBy
        if (table.Engine.SampleBy is not null)
            EmitKeyExpression(sb, "SampleBy", [table.Engine.SampleBy]);

        // TTL clauses
        if (table.Engine.Ttl is { Count: > 0 })
        {
            foreach (var ttl in table.Engine.Ttl)
            {
                if (ttl.Action is not null)
                    sb.AppendLine($"            .Ttl(\"{Escape(ttl.Expression)}\", \"{Escape(ttl.Action)}\")");
                else
                    sb.AppendLine($"            .Ttl(\"{Escape(ttl.Expression)}\")");
            }
        }

        // Indexes
        foreach (var idx in table.Indexes)
            sb.AppendLine($"            .Index(\"{Escape(idx.Name)}\", \"{Escape(idx.Expression)}\", \"{Escape(idx.Type)}\", {idx.Granularity})");

        // Projections
        foreach (var proj in table.Projections)
            sb.AppendLine($"            .Projection(\"{Escape(proj.Name)}\", \"{Escape(proj.SelectQuery)}\")");

        // Settings
        if (table.Engine.Settings is { Count: > 0 })
        {
            foreach (var (key, value) in table.Engine.Settings)
                sb.AppendLine($"            .Setting(\"{Escape(key)}\", \"{Escape(value)}\")");
        }

        // Comment
        if (table.Comment is not null)
            sb.AppendLine($"            .Comment(\"{Escape(table.Comment)}\")");

        // Column overrides
        EmitColumnOverrides(sb, table);

        sb.AppendLine("        ;");
    }

    private static void EmitEngine(StringBuilder sb, EngineSchema engine)
    {
        var knownNoArgs = new HashSet<string>
        {
            "MergeTree", "AggregatingMergeTree",
            "Log", "StripeLog", "TinyLog",
            "Memory", "Null"
        };
        var knownWithArgs = new HashSet<string>
        {
            "ReplacingMergeTree", "SummingMergeTree",
            "CollapsingMergeTree", "VersionedCollapsingMergeTree",
            "GraphiteMergeTree", "Buffer", "Distributed", "Merge",
            "File", "Join", "GenerateRandom", "KeeperMap", "URL",
            "EmbeddedRocksDB"
        };

        // Handle Replicated MergeTree engines
        if (EngineNames.IsReplicatedMergeTree(engine.EngineName))
        {
            var zooPath = engine.EngineArgs is { Count: > 0 } ? engine.EngineArgs[0] : "/clickhouse/tables/{shard}/{database}/{table}";
            var replicaName = engine.EngineArgs is { Count: > 1 } ? engine.EngineArgs[1] : "{replica}";
            var remainingArgs = engine.EngineArgs is { Count: > 2 }
                ? engine.EngineArgs.Skip(2).ToList()
                : null;

            // Emit as single .Replicated{Engine}() call — engine args from introspection are column names,
            // so we can't generate lambda references; fall back to Engine() string for those
            if (remainingArgs is { Count: > 0 })
            {
                var quotedArgs = new[] { $"\"{zooPath}\"", $"\"{replicaName}\"" };
                var allArgs = string.Join(", ", quotedArgs.Concat(remainingArgs));
                var rawEngine = $"{engine.EngineName}({allArgs})";
                sb.AppendLine($"            .Engine(\"{Escape(rawEngine)}\")");
            }
            else
            {
                sb.AppendLine($"            .{engine.EngineName}(\"{Escape(zooPath)}\", \"{Escape(replicaName)}\")");
            }
            return;
        }

        // Handle Set engine (method is SetEngine to avoid name collision)
        if (engine.EngineName == "Set")
        {
            sb.AppendLine("            .SetEngine()");
            return;
        }

        if (knownNoArgs.Contains(engine.EngineName) && (engine.EngineArgs is null || engine.EngineArgs.Count == 0))
        {
            sb.AppendLine($"            .{engine.EngineName}()");
        }
        else if (knownWithArgs.Contains(engine.EngineName) && engine.EngineArgs is { Count: > 0 })
        {
            // Engine args are column names from introspection — can't generate lambda references,
            // so fall back to raw .Engine() string
            var args = string.Join(", ", engine.EngineArgs);
            sb.AppendLine($"            .Engine(\"{engine.EngineName}({args})\")");
        }
        else if (knownWithArgs.Contains(engine.EngineName) && (engine.EngineArgs is null || engine.EngineArgs.Count == 0))
        {
            // Known engine with no args (e.g. ReplacingMergeTree with no version column)
            sb.AppendLine($"            .{engine.EngineName}()");
        }
        else
        {
            // Unknown engine — use raw Engine() string
            if (engine.EngineArgs is { Count: > 0 })
            {
                var args = string.Join(", ", engine.EngineArgs);
                sb.AppendLine($"            .Engine(\"{engine.EngineName}({args})\")");
            }
            else
            {
                sb.AppendLine($"            .Engine(\"{engine.EngineName}\")");
            }
        }
    }

    private static void EmitKeyExpression(StringBuilder sb, string methodName, IReadOnlyList<string> columns)
    {
        if (columns.Count == 0)
            return;

        // Check if all columns are simple column references (no parens, operators, etc.)
        var allSimple = columns.All(IsSimpleColumnRef);
        if (!allSimple)
        {
            var raw = string.Join(", ", columns);
            sb.AppendLine($"            // TODO: {methodName} expression: {raw}");
            return;
        }

        var props = columns.Select(c => "x." + NamingConventions.PascalCase(c)).ToList();
        if (props.Count == 1)
            sb.AppendLine($"            .{methodName}(x => {props[0]})");
        else
            sb.AppendLine($"            .{methodName}(x => new {{ {string.Join(", ", props)} }})");
    }

    private static void EmitColumnOverrides(StringBuilder sb, TableSchema table)
    {
        foreach (var col in table.Columns)
        {
            var overrides = new List<string>();

            // Type override — emit for types that need explicit configuration
            var typeCall = GetTypeOverrideCall(col.Type);
            if (typeCall is not null)
                overrides.Add(typeCall);

            // Codec
            if (col.Codec is not null)
                overrides.Add($".Codec(\"{Escape(col.Codec)}\")");

            // Default / Materialized / Alias
            if (col.Default is not null)
            {
                var method = col.Default.Kind switch
                {
                    ColumnDefaultKind.Materialized => "Materialized",
                    ColumnDefaultKind.Alias => "Alias",
                    _ => "Default"
                };
                overrides.Add($".{method}(\"{Escape(col.Default.Expression)}\")");
            }

            // Column TTL
            if (col.TtlExpression is not null)
                overrides.Add($".Ttl(\"{Escape(col.TtlExpression)}\")");

            // Comment
            if (col.Comment is not null)
                overrides.Add($".Comment(\"{Escape(col.Comment)}\")");

            if (overrides.Count == 0)
                continue;

            var propName = NamingConventions.PascalCase(col.Name);
            sb.Append($"            .Column(x => x.{propName})");
            foreach (var o in overrides)
                sb.Append(o);
            sb.AppendLine(".Table");
        }
    }

    private static string? GetTypeOverrideCall(ClickHouseType type)
    {
        return type switch
        {
            ChLowCardinality { Inner: ChString } => ".LowCardinalityString()",
            ChFixedString fs => $".FixedString({fs.N})",
            ChDateTime64 dt64 when dt64.TimeZone is not null =>
                $".DateTime64({dt64.Precision}, \"{Escape(dt64.TimeZone)}\")",
            ChDateTime64 dt64 => $".DateTime64({dt64.Precision})",
            ChDecimal dec => $".Decimal({dec.Precision}, {dec.Scale})",
            ChNullable => ".Nullable()",
            ChEnum8 => $".AsType(ClickHouseSharp.Types.TypeParser.Parse(\"{type.ToSql()}\"))",
            ChEnum16 => $".AsType(ClickHouseSharp.Types.TypeParser.Parse(\"{type.ToSql()}\"))",
            ChLowCardinality lc => $".AsType(ClickHouseSharp.Types.TypeParser.Parse(\"{type.ToSql()}\"))",
            _ => null
        };
    }

    private static void EmitMaterializedView(StringBuilder sb, MaterializedViewSchema view)
    {
        sb.AppendLine($"        builder.MaterializedView(\"{Escape(view.Name)}\")");
        sb.AppendLine($"            .SelectQuery(\"{Escape(view.SelectQuery)}\")");

        if (view.TargetTable is not null)
            sb.AppendLine($"            .ToTable(\"{Escape(view.TargetTable)}\")");

        if (view.Comment is not null)
            sb.AppendLine($"            .Comment(\"{Escape(view.Comment)}\")");

        if (view.Populate)
            sb.AppendLine("            .Populate()");

        sb.AppendLine("        ;");
    }

    private static void EmitDictionary(StringBuilder sb, DictionarySchema dict)
    {
        sb.AppendLine($"        builder.Dictionary(\"{Escape(dict.Name)}\")");

        foreach (var key in dict.PrimaryKeys)
            sb.AppendLine($"            .PrimaryKey(\"{Escape(key)}\")");

        foreach (var attr in dict.Attributes)
        {
            var args = $"\"{Escape(attr.Name)}\", \"{attr.Type.ToSql()}\"";
            if (attr.DefaultExpression is not null)
                args += $", \"{Escape(attr.DefaultExpression)}\"";
            else if (attr.IsInjective || attr.IsHierarchical)
                args += ", null";
            if (attr.IsInjective)
                args += ", isInjective: true";
            if (attr.IsHierarchical)
                args += ", isHierarchical: true";
            sb.AppendLine($"            .Attribute({args})");
        }

        // Source
        var sourceSettings = string.Join(", ",
            dict.Source.Settings.Select(kv => $"{{ \"{Escape(kv.Key)}\", \"{Escape(kv.Value)}\" }}"));
        sb.AppendLine($"            .Source(\"{Escape(dict.Source.Type)}\", new Dictionary<string, string> {{ {sourceSettings} }})");

        // Layout
        if (dict.Layout.Parameters is { Count: > 0 })
        {
            var layoutParams = string.Join(", ",
                dict.Layout.Parameters.Select(kv => $"{{ \"{Escape(kv.Key)}\", \"{Escape(kv.Value)}\" }}"));
            sb.AppendLine($"            .Layout(\"{Escape(dict.Layout.Type)}\", new Dictionary<string, string> {{ {layoutParams} }})");
        }
        else
        {
            sb.AppendLine($"            .Layout(\"{Escape(dict.Layout.Type)}\")");
        }

        // Lifetime
        sb.AppendLine($"            .Lifetime({dict.Lifetime.Min}, {dict.Lifetime.Max})");

        if (dict.Comment is not null)
            sb.AppendLine($"            .Comment(\"{Escape(dict.Comment)}\")");

        sb.AppendLine("        ;");
    }

    private static bool IsSimpleColumnRef(string expr)
    {
        // A simple column reference contains only letters, digits, and underscores
        return expr.Length > 0 && expr.All(c => char.IsLetterOrDigit(c) || c == '_');
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    internal static string GetClrTypeName(ClickHouseType chType)
    {
        try
        {
            var clrType = ClrTypeMapper.ToClr(chType);
            return FormatClrType(clrType);
        }
        catch (NotSupportedException)
        {
            return "object";
        }
    }

    private static string FormatClrType(Type type)
    {
        if (type == typeof(string)) return "string";
        if (type == typeof(bool)) return "bool";
        if (type == typeof(byte)) return "byte";
        if (type == typeof(sbyte)) return "sbyte";
        if (type == typeof(short)) return "short";
        if (type == typeof(ushort)) return "ushort";
        if (type == typeof(int)) return "int";
        if (type == typeof(uint)) return "uint";
        if (type == typeof(long)) return "long";
        if (type == typeof(ulong)) return "ulong";
        if (type == typeof(float)) return "float";
        if (type == typeof(double)) return "double";
        if (type == typeof(decimal)) return "decimal";

        var underlying = Nullable.GetUnderlyingType(type);
        if (underlying is not null)
            return FormatClrType(underlying) + "?";

        if (type.IsArray)
            return FormatClrType(type.GetElementType()!) + "[]";

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>))
        {
            var args = type.GetGenericArguments();
            return $"Dictionary<{FormatClrType(args[0])}, {FormatClrType(args[1])}>";
        }

        return type.Name;
    }
}
