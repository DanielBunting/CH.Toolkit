using System.Linq.Expressions;
using System.Text.RegularExpressions;
using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;

namespace ClickHouseSharp.Modeling;

public partial class TableBuilder<T> where T : class
{
    private readonly SchemaBuilder _schemaBuilder;
    private readonly string _tableName;
    private readonly Dictionary<string, ColumnBuilder<T>> _columnOverrides = new();
    private string _engineName = "MergeTree";
    private List<string>? _engineArgs;
    private List<string>? _orderBy;
    private List<string>? _partitionBy;
    private string? _primaryKey;
    private string? _sampleBy;
    private readonly List<SkippingIndexDef> _indexes = [];
    private readonly List<ProjectionDef> _projections = [];
    private readonly Dictionary<string, string> _settings = new();
    private readonly List<TtlClause> _ttls = [];
    private string? _comment;
    private string? _rawEngine;
    private string? _cluster;

    internal TableBuilder(SchemaBuilder schemaBuilder, string tableName)
    {
        _schemaBuilder = schemaBuilder;
        _tableName = tableName;
    }

    public DatabaseSchema Build(string database) => _schemaBuilder.Build(database);

    public MaterializedViewBuilder MaterializedView(string viewName) =>
        _schemaBuilder.MaterializedView(viewName);

    public DictionaryBuilder Dictionary(string dictionaryName) =>
        _schemaBuilder.Dictionary(dictionaryName);

    // Engine methods
    public TableBuilder<T> MergeTree() { _engineName = "MergeTree"; _rawEngine = null; return this; }
    public TableBuilder<T> ReplacingMergeTree(Expression<Func<T, object>>? versionColumn = null)
    {
        _engineName = "ReplacingMergeTree";
        _rawEngine = null;
        if (versionColumn is not null)
            _engineArgs = [GetMemberName(versionColumn)];
        return this;
    }
    public TableBuilder<T> SummingMergeTree(params Expression<Func<T, object>>[] sumColumns)
    {
        _engineName = "SummingMergeTree";
        _rawEngine = null;
        if (sumColumns.Length > 0)
            _engineArgs = sumColumns.Select(GetMemberName).ToList();
        return this;
    }
    public TableBuilder<T> AggregatingMergeTree() { _engineName = "AggregatingMergeTree"; _rawEngine = null; return this; }
    public TableBuilder<T> CollapsingMergeTree(Expression<Func<T, object>> signColumn)
    {
        _engineName = "CollapsingMergeTree";
        _rawEngine = null;
        _engineArgs = [GetMemberName(signColumn)];
        return this;
    }
    public TableBuilder<T> VersionedCollapsingMergeTree(Expression<Func<T, object>> signColumn, Expression<Func<T, object>> versionColumn)
    {
        _engineName = "VersionedCollapsingMergeTree";
        _rawEngine = null;
        _engineArgs = [GetMemberName(signColumn), GetMemberName(versionColumn)];
        return this;
    }
    public TableBuilder<T> GraphiteMergeTree(string configSection)
    {
        _engineName = "GraphiteMergeTree";
        _rawEngine = null;
        _engineArgs = [configSection];
        return this;
    }

    // Log family engines
    public TableBuilder<T> Log() { _engineName = "Log"; _rawEngine = null; _engineArgs = null; return this; }
    public TableBuilder<T> StripeLog() { _engineName = "StripeLog"; _rawEngine = null; _engineArgs = null; return this; }
    public TableBuilder<T> TinyLog() { _engineName = "TinyLog"; _rawEngine = null; _engineArgs = null; return this; }

    // Special engines
    public TableBuilder<T> Memory() { _engineName = "Memory"; _rawEngine = null; _engineArgs = null; return this; }
    public TableBuilder<T> Null() { _engineName = "Null"; _rawEngine = null; _engineArgs = null; return this; }
    public TableBuilder<T> SetEngine() { _engineName = "Set"; _rawEngine = null; _engineArgs = null; return this; }
    public TableBuilder<T> EmbeddedRocksDB(int? ttl = null)
    {
        _engineName = "EmbeddedRocksDB";
        _rawEngine = null;
        _engineArgs = ttl.HasValue ? [ttl.Value.ToString()] : null;
        return this;
    }

    // Utility engines
    public TableBuilder<T> Buffer(string database, string table, int numLayers, int minTime, int maxTime, int minRows, int maxRows, int minBytes, int maxBytes)
    {
        _engineName = "Buffer";
        _rawEngine = null;
        _engineArgs = [database, table, numLayers.ToString(), minTime.ToString(), maxTime.ToString(), minRows.ToString(), maxRows.ToString(), minBytes.ToString(), maxBytes.ToString()];
        return this;
    }
    public TableBuilder<T> Distributed(string cluster, string database, string table, string? shardingKey = null)
    {
        _engineName = "Distributed";
        _rawEngine = null;
        _engineArgs = shardingKey is not null ? [cluster, database, table, shardingKey] : [cluster, database, table];
        return this;
    }
    public TableBuilder<T> Merge(string database, string tableNameRegex)
    {
        _engineName = "Merge";
        _rawEngine = null;
        _engineArgs = [database, tableNameRegex];
        return this;
    }
    public TableBuilder<T> File(string format)
    {
        _engineName = "File";
        _rawEngine = null;
        _engineArgs = [format];
        return this;
    }
    public TableBuilder<T> Join(string strictness, string type, params string[] keys)
    {
        _engineName = "Join";
        _rawEngine = null;
        _engineArgs = [strictness, type, .. keys];
        return this;
    }
    public TableBuilder<T> GenerateRandom(int? randomSeed = null, int? maxStringLength = null, int? maxArrayLength = null)
    {
        _engineName = "GenerateRandom";
        _rawEngine = null;
        var args = new List<string>();
        if (randomSeed.HasValue) args.Add(randomSeed.Value.ToString());
        if (maxStringLength.HasValue) args.Add(maxStringLength.Value.ToString());
        if (maxArrayLength.HasValue) args.Add(maxArrayLength.Value.ToString());
        _engineArgs = args.Count > 0 ? args : null;
        return this;
    }
    public TableBuilder<T> KeeperMap(string rootPath, int? keysLimit = null)
    {
        _engineName = "KeeperMap";
        _rawEngine = null;
        _engineArgs = keysLimit.HasValue ? [rootPath, keysLimit.Value.ToString()] : [rootPath];
        return this;
    }
    public TableBuilder<T> Url(string url, string format)
    {
        _engineName = "URL";
        _rawEngine = null;
        _engineArgs = [url, format];
        return this;
    }

    // Replicated MergeTree family engines
    public TableBuilder<T> ReplicatedMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null)
    {
        _engineName = "ReplicatedMergeTree";
        _rawEngine = null;
        _engineArgs = BuildReplicatedArgs(zooPath, replicaName);
        _cluster = cluster;
        return this;
    }
    public TableBuilder<T> ReplicatedReplacingMergeTree(Expression<Func<T, object>>? versionColumn = null, string? zooPath = null, string? replicaName = null, string? cluster = null)
    {
        _engineName = "ReplicatedReplacingMergeTree";
        _rawEngine = null;
        _engineArgs = BuildReplicatedArgs(zooPath, replicaName);
        if (versionColumn is not null)
            _engineArgs.Add(GetMemberName(versionColumn));
        _cluster = cluster;
        return this;
    }
    public TableBuilder<T> ReplicatedSummingMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null, params Expression<Func<T, object>>[] sumColumns)
    {
        _engineName = "ReplicatedSummingMergeTree";
        _rawEngine = null;
        _engineArgs = BuildReplicatedArgs(zooPath, replicaName);
        if (sumColumns.Length > 0)
            _engineArgs.AddRange(sumColumns.Select(GetMemberName));
        _cluster = cluster;
        return this;
    }
    public TableBuilder<T> ReplicatedAggregatingMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null)
    {
        _engineName = "ReplicatedAggregatingMergeTree";
        _rawEngine = null;
        _engineArgs = BuildReplicatedArgs(zooPath, replicaName);
        _cluster = cluster;
        return this;
    }
    public TableBuilder<T> ReplicatedCollapsingMergeTree(Expression<Func<T, object>> signColumn, string? zooPath = null, string? replicaName = null, string? cluster = null)
    {
        _engineName = "ReplicatedCollapsingMergeTree";
        _rawEngine = null;
        _engineArgs = BuildReplicatedArgs(zooPath, replicaName);
        _engineArgs.Add(GetMemberName(signColumn));
        _cluster = cluster;
        return this;
    }
    public TableBuilder<T> ReplicatedVersionedCollapsingMergeTree(Expression<Func<T, object>> signColumn, Expression<Func<T, object>> versionColumn, string? zooPath = null, string? replicaName = null, string? cluster = null)
    {
        _engineName = "ReplicatedVersionedCollapsingMergeTree";
        _rawEngine = null;
        _engineArgs = BuildReplicatedArgs(zooPath, replicaName);
        _engineArgs.Add(GetMemberName(signColumn));
        _engineArgs.Add(GetMemberName(versionColumn));
        _cluster = cluster;
        return this;
    }
    public TableBuilder<T> ReplicatedGraphiteMergeTree(string configSection, string? zooPath = null, string? replicaName = null, string? cluster = null)
    {
        _engineName = "ReplicatedGraphiteMergeTree";
        _rawEngine = null;
        _engineArgs = BuildReplicatedArgs(zooPath, replicaName);
        _engineArgs.Add(configSection);
        _cluster = cluster;
        return this;
    }

    private static List<string> BuildReplicatedArgs(string? zooPath, string? replicaName) =>
        [zooPath ?? "/clickhouse/tables/{shard}/{database}/{table}", replicaName ?? "{replica}"];

    // Structured engine overload (non-raw) — requires at least one arg to disambiguate from raw overload
    public TableBuilder<T> Engine(string engineName, string firstArg, params string[] moreArgs)
    {
        _engineName = engineName;
        _rawEngine = null;
        _engineArgs = [firstArg, .. moreArgs];
        return this;
    }

    // Raw engine expression (backward-compatible)
    public TableBuilder<T> Engine(string engineExpression) { _rawEngine = engineExpression; return this; }

    // Keys and partitioning
    public TableBuilder<T> OrderBy(Expression<Func<T, object>> keySelector)
    {
        _orderBy = GetMemberNames(keySelector);
        return this;
    }
    public TableBuilder<T> PartitionBy(Expression<Func<T, object>> keySelector)
    {
        _partitionBy = GetMemberNames(keySelector);
        return this;
    }
    public TableBuilder<T> PartitionByMonth(Expression<Func<T, object>> dateColumn)
    {
        _partitionBy = [$"toYYYYMM({GetMemberName(dateColumn)})"];
        return this;
    }
    public TableBuilder<T> PrimaryKey(Expression<Func<T, object>> keySelector)
    {
        var names = GetMemberNames(keySelector);
        _primaryKey = names.Count == 1 ? names[0] : $"({string.Join(", ", names)})";
        return this;
    }
    public TableBuilder<T> SampleBy(Expression<Func<T, object>> keySelector)
    {
        _sampleBy = GetMemberName(keySelector);
        return this;
    }

    // Column configuration
    public ColumnBuilder<T> Column(Expression<Func<T, object>> column)
    {
        var name = GetRawMemberName(column);
        if (!_columnOverrides.TryGetValue(name, out var builder))
        {
            builder = new ColumnBuilder<T>(this, name);
            _columnOverrides[name] = builder;
        }
        return builder;
    }

    // Table-level features
    public TableBuilder<T> Ttl(string expression, string? action = null) { _ttls.Add(new TtlClause(expression, action)); return this; }
    public TableBuilder<T> Index(string name, string expression, string type, int granularity) { _indexes.Add(new SkippingIndexDef(name, expression, type, granularity)); return this; }
    public TableBuilder<T> Projection(string name, string selectQuery) { _projections.Add(new ProjectionDef(name, selectQuery)); return this; }
    public TableBuilder<T> Setting(string key, string value) { _settings[key] = value; return this; }
    public TableBuilder<T> Comment(string comment) { _comment = comment; return this; }

    internal TableSchema Build()
    {
        var properties = typeof(T).GetProperties()
            .Where(p => p.CanRead)
            .ToList();

        var columns = new List<ColumnSchema>();
        foreach (var prop in properties)
        {
            var snakeName = ToSnakeCase(prop.Name);
            var chType = ClrTypeMapper.FromClr(prop.PropertyType, _schemaBuilder.TypeMappings);

            if (_columnOverrides.TryGetValue(prop.Name, out var cb))
            {
                if (cb.TypeOverride is not null)
                    chType = cb.TypeOverride;
                if (cb.IsNullable && chType is not ChNullable)
                    chType = new ChNullable(chType);

                columns.Add(new ColumnSchema(
                    snakeName, chType, cb.DefaultValue, cb.CommentValue, cb.CodecValue, cb.TtlExpressionValue));
            }
            else
            {
                columns.Add(new ColumnSchema(snakeName, chType));
            }
        }

        var engineSchema = BuildEngineSchema();

        return new TableSchema(
            _tableName,
            columns,
            engineSchema,
            _indexes,
            _projections,
            _comment,
            _cluster
        );
    }

    private EngineSchema BuildEngineSchema()
    {
        if (_rawEngine is not null)
        {
            return new EngineSchema(_rawEngine, OrderBy: _orderBy ?? []);
        }

        return new EngineSchema(
            _engineName,
            _engineArgs,
            _orderBy ?? [],
            _partitionBy,
            _primaryKey,
            _sampleBy,
            _ttls.Count > 0 ? _ttls : null,
            _settings.Count > 0 ? _settings : null
        );
    }

    private static string GetRawMemberName(Expression<Func<T, object>> expression)
    {
        var body = expression.Body;
        if (body is UnaryExpression { NodeType: ExpressionType.Convert } unary)
            body = unary.Operand;

        return body switch
        {
            MemberExpression member => member.Member.Name,
            _ => throw new ArgumentException($"Expression must be a property access, got: {body.NodeType}")
        };
    }

    private static string GetMemberName(Expression<Func<T, object>> expression) =>
        ToSnakeCase(GetRawMemberName(expression));

    private static List<string> GetMemberNames(Expression<Func<T, object>> expression)
    {
        var body = expression.Body;
        if (body is UnaryExpression { NodeType: ExpressionType.Convert } unary)
            body = unary.Operand;

        return body switch
        {
            NewExpression newExpr when newExpr.Members is not null =>
                newExpr.Members.Select(m => ToSnakeCase(m.Name)).ToList(),
            MemberExpression member => [ToSnakeCase(member.Member.Name)],
            _ => throw new ArgumentException($"Expression must be a property access or anonymous type, got: {body.NodeType}")
        };
    }

    internal static string ToSnakeCase(string name)
    {
        return SnakeCaseRegex().Replace(name, "$1_$2").ToLowerInvariant();
    }

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex SnakeCaseRegex();
}
