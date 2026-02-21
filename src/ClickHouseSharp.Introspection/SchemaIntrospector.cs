using System.Data;
using System.Data.Common;
using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;

namespace ClickHouseSharp.Introspection;

public class SchemaIntrospector
{
    private readonly DbConnection _connection;

    public SchemaIntrospector(DbConnection connection)
    {
        _connection = connection;
    }

    public async Task<DatabaseSchema> IntrospectAsync(string database, CancellationToken ct = default)
    {
        return await IntrospectCoreAsync(database, null, ct);
    }

    public async Task<DatabaseSchema> IntrospectAsync(string database, IReadOnlyList<string> tableNames, CancellationToken ct = default)
    {
        return await IntrospectCoreAsync(database, tableNames, ct);
    }

    private async Task<DatabaseSchema> IntrospectCoreAsync(string database, IReadOnlyList<string>? tableNames, CancellationToken ct)
    {
        var tables = await GetTablesAsync(database, tableNames, ct);
        var columns = await GetColumnsAsync(database, tableNames, ct);
        var indexes = await GetIndexesAsync(database, tableNames, ct);
        var projections = await GetProjectionsAsync(database, tableNames, ct);
        var mvInfos = await GetMaterializedViewsAsync(database, ct);
        var dictInfos = await GetDictionariesAsync(database, ct);

        var tableSchemas = new List<TableSchema>();

        foreach (var table in tables)
        {
            var tableName = table.Name;
            var tableColumns = columns.Where(c => c.TableName == tableName)
                .Select(c => new ColumnSchema(
                    c.Name,
                    ClickHouseTypeParser.Parse(c.Type),
                    ParseDefault(c.DefaultKind, c.DefaultExpression),
                    string.IsNullOrEmpty(c.Comment) ? null : c.Comment,
                    string.IsNullOrEmpty(c.Codec) ? null : c.Codec,
                    string.IsNullOrEmpty(c.TtlExpression) ? null : c.TtlExpression,
                    c.IsInPrimaryKey,
                    c.IsInSortingKey
                ))
                .ToList();

            var tableIndexes = indexes.Where(i => i.TableName == tableName)
                .Select(i => new SkippingIndexDef(i.Name, i.Expression, i.Type, i.Granularity))
                .ToList();

            var tableProjections = projections.Where(p => p.TableName == tableName)
                .Select(p => new ProjectionDef(p.Name, p.Query))
                .ToList();

            var parsedEngine = CreateTableParser.ParseEngineClause(table.CreateTableQuery);

            var orderByList = ParseKeyExpression(table.SortingKey);
            var partitionByList = string.IsNullOrEmpty(table.PartitionKey) ? null : ParseKeyExpression(table.PartitionKey);
            var primaryKey = string.IsNullOrEmpty(table.PrimaryKey) ? null : table.PrimaryKey;
            var sampleBy = string.IsNullOrEmpty(table.SamplingKey) ? null : table.SamplingKey;

            var engineSchema = new EngineSchema(
                table.Engine,
                ParseEngineArgs(table.EngineFull, table.Engine),
                orderByList,
                partitionByList,
                primaryKey,
                sampleBy,
                parsedEngine.Ttl,
                parsedEngine.Settings
            );

            tableSchemas.Add(new TableSchema(
                tableName,
                tableColumns,
                engineSchema,
                tableIndexes,
                tableProjections,
                string.IsNullOrEmpty(table.Comment) ? null : table.Comment
            ));
        }

        var mvSchemas = new List<MaterializedViewSchema>();
        foreach (var mvInfo in mvInfos)
        {
            var parsed = CreateTableParser.ParseMaterializedView(mvInfo.CreateTableQuery);
            mvSchemas.Add(new MaterializedViewSchema(
                mvInfo.Name,
                parsed.SelectQuery,
                parsed.TargetTable,
                parsed.Engine,
                Comment: string.IsNullOrEmpty(mvInfo.Comment) ? null : mvInfo.Comment,
                Populate: parsed.Populate
            ));
        }

        var dictSchemas = new List<DictionarySchema>();
        foreach (var dictInfo in dictInfos)
        {
            var primaryKeys = dictInfo.KeyNames;
            var attributes = new List<DictionaryAttribute>();
            for (var i = 0; i < dictInfo.AttributeNames.Length; i++)
            {
                attributes.Add(new DictionaryAttribute(
                    dictInfo.AttributeNames[i],
                    ClickHouseTypeParser.Parse(dictInfo.AttributeTypes[i])
                ));
            }

            var sourceSettings = new Dictionary<string, string>();
            for (var i = 0; i < dictInfo.SourceSettingNames.Length; i++)
                sourceSettings[dictInfo.SourceSettingNames[i]] = dictInfo.SourceSettingValues[i];

            var layoutParams = dictInfo.LayoutParams.Length > 0
                ? ParseLayoutParams(dictInfo.LayoutParams)
                : null;

            dictSchemas.Add(new DictionarySchema(
                dictInfo.Name,
                primaryKeys.ToList(),
                attributes,
                new DictionarySourceConfig(dictInfo.Source, sourceSettings),
                new DictionaryLayout(dictInfo.LayoutType, layoutParams),
                new DictionaryLifetime(
                    Convert.ToInt32(dictInfo.LifetimeMin),
                    Convert.ToInt32(dictInfo.LifetimeMax)),
                string.IsNullOrEmpty(dictInfo.Comment) ? null : dictInfo.Comment
            ));
        }

        return new DatabaseSchema(database, tableSchemas, mvSchemas, dictSchemas);
    }

    private static ColumnDefault? ParseDefault(string? kind, string? expression)
    {
        if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(expression))
            return null;

        var defaultKind = kind!.ToUpperInvariant() switch
        {
            "DEFAULT" => ColumnDefaultKind.Default,
            "MATERIALIZED" => ColumnDefaultKind.Materialized,
            "ALIAS" => ColumnDefaultKind.Alias,
            "EPHEMERAL" => ColumnDefaultKind.Ephemeral,
            _ => (ColumnDefaultKind?)null
        };

        return defaultKind.HasValue ? new ColumnDefault(defaultKind.Value, expression!) : null;
    }

    private static List<string> ParseKeyExpression(string? keyExpr)
    {
        if (string.IsNullOrEmpty(keyExpr)) return [];

        // Handle tuple() wrapping
        var trimmed = keyExpr!.Trim();
        if (trimmed.StartsWith("tuple(", StringComparison.OrdinalIgnoreCase) && trimmed.EndsWith(')'))
            trimmed = trimmed[6..^1];

        // Split on top-level commas
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < trimmed.Length; i++)
        {
            switch (trimmed[i])
            {
                case '(' or '[': depth++; break;
                case ')' or ']': depth--; break;
                case ',' when depth == 0:
                    parts.Add(trimmed[start..i].Trim());
                    start = i + 1;
                    break;
            }
        }
        if (start < trimmed.Length)
            parts.Add(trimmed[start..].Trim());

        return parts.Where(p => !string.IsNullOrEmpty(p)).ToList();
    }

    private static List<string>? ParseEngineArgs(string? engineFull, string engineName)
    {
        if (string.IsNullOrEmpty(engineFull)) return null;

        var full = engineFull!.Trim();

        // Engine args immediately follow the engine name, e.g. "ReplacingMergeTree(ver)"
        // CH 25.3+ engine_full may include ORDER BY/SETTINGS after engine name without parens:
        //   "MergeTree ORDER BY (a, b) SETTINGS ..." — no engine args here.
        // Only look for '(' right after the engine name (with optional whitespace).
        if (!full.StartsWith(engineName, StringComparison.Ordinal)) return null;
        var pos = engineName.Length;
        while (pos < full.Length && char.IsWhiteSpace(full[pos])) pos++;
        if (pos >= full.Length || full[pos] != '(') return null;

        var parenStart = pos;

        // Balanced paren scan to find matching close
        var depth = 0;
        var parenEnd = -1;
        for (var i = parenStart; i < full.Length; i++)
        {
            switch (full[i])
            {
                case '(': depth++; break;
                case ')':
                    depth--;
                    if (depth == 0) { parenEnd = i; goto done; }
                    break;
            }
        }
        done:
        if (parenEnd < 0) return null;

        var argsStr = full[(parenStart + 1)..parenEnd].Trim();
        if (string.IsNullOrEmpty(argsStr)) return null;

        return CreateTableParser.SplitTopLevel(argsStr, ',').Select(a => a.Trim()).Where(a => !string.IsNullOrEmpty(a)).ToList();
    }

    private async Task<List<TableInfo>> GetTablesAsync(string database, IReadOnlyList<string>? tableNames, CancellationToken ct)
    {
        var sql = """
            SELECT name, engine, engine_full, create_table_query,
                   partition_key, sorting_key, primary_key, sampling_key, comment
            FROM system.tables
            WHERE database = {database:String}
            AND engine NOT IN ('MaterializedView')
            AND name NOT LIKE '.inner%'
            """;

        if (tableNames is { Count: > 0 })
            sql += $" AND name IN ({string.Join(", ", tableNames.Select(n => $"'{n}'"))})";

        sql += " ORDER BY name";

        return await ExecuteQueryAsync(sql, database, reader => new TableInfo(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetString(5),
            reader.GetString(6),
            reader.GetString(7),
            reader.GetString(8)
        ), ct);
    }

    private async Task<List<MaterializedViewInfo>> GetMaterializedViewsAsync(
        string database, CancellationToken ct)
    {
        var sql = """
            SELECT name, engine_full, create_table_query, comment
            FROM system.tables
            WHERE database = {database:String}
            AND engine = 'MaterializedView'
            ORDER BY name
            """;

        return await ExecuteQueryAsync(sql, database, reader => new MaterializedViewInfo(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3)
        ), ct);
    }

    private async Task<List<ColumnInfo>> GetColumnsAsync(string database, IReadOnlyList<string>? tableNames, CancellationToken ct)
    {
        var sql = """
            SELECT table, name, type, default_kind, default_expression,
                   comment, compression_codec,
                   is_in_primary_key, is_in_sorting_key
            FROM system.columns
            WHERE database = {database:String}
            """;

        if (tableNames is { Count: > 0 })
            sql += $" AND table IN ({string.Join(", ", tableNames.Select(n => $"'{n}'"))})";

        sql += " ORDER BY table, position";

        return await ExecuteQueryAsync(sql, database, reader => new ColumnInfo(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetString(5),
            reader.GetString(6),
            "",
            reader.GetByte(7) == 1,
            reader.GetByte(8) == 1
        ), ct);
    }

    private async Task<List<IndexInfo>> GetIndexesAsync(string database, IReadOnlyList<string>? tableNames, CancellationToken ct)
    {
        var sql = """
            SELECT table, name, expr, type, granularity
            FROM system.data_skipping_indices
            WHERE database = {database:String}
            """;

        if (tableNames is { Count: > 0 })
            sql += $" AND table IN ({string.Join(", ", tableNames.Select(n => $"'{n}'"))})";

        sql += " ORDER BY table, name";

        return await ExecuteQueryAsync(sql, database, reader => new IndexInfo(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            Convert.ToInt32(reader.GetValue(4))
        ), ct);
    }

    private async Task<List<ProjectionInfo>> GetProjectionsAsync(string database, IReadOnlyList<string>? tableNames, CancellationToken ct)
    {
        try
        {
            var sql = """
                SELECT table, name, query
                FROM system.projections
                WHERE database = {database:String}
                """;

            if (tableNames is { Count: > 0 })
                sql += $" AND table IN ({string.Join(", ", tableNames.Select(n => $"'{n}'"))})";

            sql += " ORDER BY table, name";

            return await ExecuteQueryAsync(sql, database, reader => new ProjectionInfo(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2)
            ), ct);
        }
        catch
        {
            // system.projections may not exist in older ClickHouse versions
            return [];
        }
    }

    private async Task<List<T>> ExecuteQueryAsync<T>(string sql, string database, Func<DbDataReader, T> mapper, CancellationToken ct)
    {
        await using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;

        var param = cmd.CreateParameter();
        param.ParameterName = "database";
        param.Value = database;
        cmd.Parameters.Add(param);

        if (_connection.State != ConnectionState.Open)
            await _connection.OpenAsync(ct);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var results = new List<T>();
        while (await reader.ReadAsync(ct))
            results.Add(mapper(reader));
        return results;
    }

    private async Task<List<DictionaryInfo>> GetDictionariesAsync(string database, CancellationToken ct)
    {
        try
        {
            var sql = """
                SELECT name, source, type,
                       key.names, key.types,
                       attribute.names, attribute.types,
                       lifetime_min, lifetime_max, comment
                FROM system.dictionaries
                WHERE database = {database:String}
                ORDER BY name
                """;

            return await ExecuteQueryAsync(sql, database, reader =>
            {
                var keyNames = (string[])reader.GetValue(3);
                var attributeNames = (string[])reader.GetValue(5);
                var attributeTypes = (string[])reader.GetValue(6);

                // Parse source settings from the source string
                var sourceStr = reader.GetString(1);
                var (sourceType, settingNames, settingValues) = ParseSourceString(sourceStr);

                return new DictionaryInfo(
                    reader.GetString(0),
                    sourceType,
                    reader.GetString(2),
                    keyNames,
                    attributeNames,
                    attributeTypes,
                    settingNames,
                    settingValues,
                    "",
                    Convert.ToInt64(reader.GetValue(7)),
                    Convert.ToInt64(reader.GetValue(8)),
                    reader.GetString(9)
                );
            }, ct);
        }
        catch
        {
            return [];
        }
    }

    private static (string SourceType, string[] SettingNames, string[] SettingValues) ParseSourceString(string source)
    {
        // Source string format: "ClickHouse: db.table ..." or just the source type
        var parts = source.Split(':', 2);
        var sourceType = parts[0].Trim().ToUpperInvariant();

        return (sourceType switch
        {
            "CLICKHOUSE" => "CLICKHOUSE",
            "MYSQL" => "MYSQL",
            "FILE" => "FILE",
            "HTTP" => "HTTP",
            _ => sourceType
        }, [], []);
    }

    private static Dictionary<string, string>? ParseLayoutParams(string layoutParams)
    {
        if (string.IsNullOrWhiteSpace(layoutParams)) return null;

        var result = new Dictionary<string, string>();
        var parts = layoutParams.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            var kv = part.Split('=', 2, StringSplitOptions.TrimEntries);
            if (kv.Length == 2)
                result[kv[0].ToUpperInvariant()] = kv[1];
        }
        return result.Count > 0 ? result : null;
    }

    private sealed record TableInfo(string Name, string Engine, string EngineFull, string CreateTableQuery,
        string PartitionKey, string SortingKey, string PrimaryKey, string SamplingKey, string Comment);

    private sealed record MaterializedViewInfo(string Name, string EngineFull, string CreateTableQuery, string Comment);

    private sealed record ColumnInfo(string TableName, string Name, string Type,
        string DefaultKind, string DefaultExpression, string Comment,
        string Codec, string TtlExpression, bool IsInPrimaryKey, bool IsInSortingKey);

    private sealed record IndexInfo(string TableName, string Name, string Expression, string Type, int Granularity);

    private sealed record ProjectionInfo(string TableName, string Name, string Query);

    private sealed record DictionaryInfo(
        string Name, string Source, string LayoutType,
        string[] KeyNames,
        string[] AttributeNames, string[] AttributeTypes,
        string[] SourceSettingNames, string[] SourceSettingValues,
        string LayoutParams,
        long LifetimeMin, long LifetimeMax, string Comment);
}
