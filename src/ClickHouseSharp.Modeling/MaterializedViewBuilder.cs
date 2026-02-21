using ClickHouseSharp.Query;
using ClickHouseSharp.Schema;

namespace ClickHouseSharp.Modeling;

public class MaterializedViewBuilder
{
    private readonly SchemaBuilder _schemaBuilder;
    private readonly string _viewName;
    private string _selectQuery = "";
    private string? _targetTable;
    private string? _engineName;
    private List<string>? _engineArgs;
    private List<string>? _orderBy;
    private List<string>? _partitionBy;
    private readonly Dictionary<string, string> _settings = new();
    private string? _comment;
    private bool _populate;
    private string? _cluster;

    internal MaterializedViewBuilder(SchemaBuilder schemaBuilder, string viewName)
    {
        _schemaBuilder = schemaBuilder;
        _viewName = viewName;
    }

    public MaterializedViewBuilder SelectQuery(string sql)
    { _selectQuery = sql; return this; }

    public MaterializedViewBuilder Select<T>(Func<IClickHouseQueryable<T>, IClickHouseQueryable<T>> queryFactory)
    {
        var query = queryFactory(Query.Query.From<T>());
        _selectQuery = query.ToSql();
        return this;
    }

    public MaterializedViewBuilder Select(Func<FluentQueryBuilder, FluentQueryBuilder> queryFactory)
    {
        // Provide a dummy builder — the factory should call FluentQueryBuilder.From()
        var builder = queryFactory(FluentQueryBuilder.From("__placeholder__"));
        _selectQuery = builder.ToSql();
        return this;
    }

    public MaterializedViewBuilder ToTable(string targetTable)
    { _targetTable = targetTable; return this; }

    // MergeTree family engines
    public MaterializedViewBuilder MergeTree()
    { _engineName = "MergeTree"; _engineArgs = null; return this; }

    public MaterializedViewBuilder ReplacingMergeTree()
    { _engineName = "ReplacingMergeTree"; _engineArgs = null; return this; }

    public MaterializedViewBuilder SummingMergeTree()
    { _engineName = "SummingMergeTree"; _engineArgs = null; return this; }

    public MaterializedViewBuilder AggregatingMergeTree()
    { _engineName = "AggregatingMergeTree"; _engineArgs = null; return this; }

    public MaterializedViewBuilder CollapsingMergeTree(string signColumn)
    { _engineName = "CollapsingMergeTree"; _engineArgs = [signColumn]; return this; }

    public MaterializedViewBuilder VersionedCollapsingMergeTree(string signColumn, string versionColumn)
    { _engineName = "VersionedCollapsingMergeTree"; _engineArgs = [signColumn, versionColumn]; return this; }

    public MaterializedViewBuilder GraphiteMergeTree(string configSection)
    { _engineName = "GraphiteMergeTree"; _engineArgs = [configSection]; return this; }

    // Special engines
    public MaterializedViewBuilder Memory()
    { _engineName = "Memory"; _engineArgs = null; return this; }

    public MaterializedViewBuilder Null()
    { _engineName = "Null"; _engineArgs = null; return this; }

    // Replicated MergeTree family engines
    public MaterializedViewBuilder ReplicatedMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _cluster = cluster; return this; }

    public MaterializedViewBuilder ReplicatedReplacingMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null, params string[] args)
    { _engineName = "ReplicatedReplacingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); if (args.Length > 0) _engineArgs.AddRange(args); _cluster = cluster; return this; }

    public MaterializedViewBuilder ReplicatedSummingMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null, params string[] args)
    { _engineName = "ReplicatedSummingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); if (args.Length > 0) _engineArgs.AddRange(args); _cluster = cluster; return this; }

    public MaterializedViewBuilder ReplicatedAggregatingMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedAggregatingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _cluster = cluster; return this; }

    public MaterializedViewBuilder ReplicatedCollapsingMergeTree(string signColumn, string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedCollapsingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _engineArgs.Add(signColumn); _cluster = cluster; return this; }

    public MaterializedViewBuilder ReplicatedVersionedCollapsingMergeTree(string signColumn, string versionColumn, string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedVersionedCollapsingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _engineArgs.Add(signColumn); _engineArgs.Add(versionColumn); _cluster = cluster; return this; }

    public MaterializedViewBuilder ReplicatedGraphiteMergeTree(string configSection, string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedGraphiteMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _engineArgs.Add(configSection); _cluster = cluster; return this; }

    private static List<string> BuildReplicatedArgs(string? zooPath, string? replicaName) =>
        [zooPath ?? "/clickhouse/tables/{shard}/{database}/{table}", replicaName ?? "{replica}"];

    // Structured engine overload
    public MaterializedViewBuilder Engine(string engineName, string firstArg, params string[] moreArgs)
    {
        _engineName = engineName;
        _engineArgs = [firstArg, .. moreArgs];
        return this;
    }

    // Raw engine name (backward-compatible, no args)
    public MaterializedViewBuilder Engine(string engineName)
    { _engineName = engineName; _engineArgs = null; return this; }

    public MaterializedViewBuilder OrderBy(params string[] columns)
    { _orderBy = columns.ToList(); return this; }

    public MaterializedViewBuilder PartitionBy(params string[] columns)
    { _partitionBy = columns.ToList(); return this; }

    public MaterializedViewBuilder Setting(string key, string value)
    { _settings[key] = value; return this; }

    public MaterializedViewBuilder Comment(string comment)
    { _comment = comment; return this; }

    public MaterializedViewBuilder Populate()
    { _populate = true; return this; }

    public DatabaseSchema Build(string database) => _schemaBuilder.Build(database);

    public MaterializedViewBuilder MaterializedView(string viewName) =>
        _schemaBuilder.MaterializedView(viewName);

    internal MaterializedViewSchema BuildSchema()
    {
        if (_engineName is null)
        {
            return new MaterializedViewSchema(
                _viewName, _selectQuery, _targetTable, null,
                Comment: _comment, Populate: _populate);
        }

        EngineSchema engine = new(
            _engineName,
            _engineArgs,
            _orderBy ?? [],
            _partitionBy,
            Settings: _settings.Count > 0 ? _settings : null);

        return new MaterializedViewSchema(
            _viewName, _selectQuery, _targetTable, engine,
            Comment: _comment, Populate: _populate, OnCluster: _cluster);
    }
}
