using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;

namespace ClickHouseSharp.Migrations;

public class MigrationTableBuilder
{
    private readonly string _name;
    private readonly List<ColumnSchema> _columns = [];
    private string _engineName = "MergeTree";
    private List<string>? _engineArgs;
    private List<string>? _orderBy;
    private List<string>? _partitionBy;
    private string? _primaryKey;
    private readonly List<SkippingIndexDef> _indexes = [];
    private readonly List<ProjectionDef> _projections = [];
    private readonly Dictionary<string, string> _settings = new();
    private readonly List<TtlClause> _ttls = [];
    private string? _cluster;

    internal MigrationTableBuilder(string name) => _name = name;

    public MigrationTableBuilder Column(string name, string type, Action<MigrationColumnBuilder>? configure = null)
    {
        var colBuilder = new MigrationColumnBuilder();
        configure?.Invoke(colBuilder);
        _columns.Add(new ColumnSchema(name, ClickHouseTypeParser.Parse(type),
            colBuilder.DefaultValue, colBuilder.Comment, colBuilder.Codec));
        return this;
    }

    // MergeTree family engines
    public MigrationTableBuilder MergeTree() { _engineName = "MergeTree"; _engineArgs = null; return this; }
    public MigrationTableBuilder ReplacingMergeTree(params string[] args)
    {
        _engineName = "ReplacingMergeTree";
        if (args.Length > 0) _engineArgs = [.. args];
        else _engineArgs = null;
        return this;
    }
    public MigrationTableBuilder SummingMergeTree(params string[] args)
    {
        _engineName = "SummingMergeTree";
        if (args.Length > 0) _engineArgs = [.. args];
        else _engineArgs = null;
        return this;
    }
    public MigrationTableBuilder AggregatingMergeTree() { _engineName = "AggregatingMergeTree"; _engineArgs = null; return this; }
    public MigrationTableBuilder CollapsingMergeTree(string signColumn)
    {
        _engineName = "CollapsingMergeTree";
        _engineArgs = [signColumn];
        return this;
    }
    public MigrationTableBuilder VersionedCollapsingMergeTree(string signColumn, string versionColumn)
    {
        _engineName = "VersionedCollapsingMergeTree";
        _engineArgs = [signColumn, versionColumn];
        return this;
    }
    public MigrationTableBuilder GraphiteMergeTree(string configSection)
    {
        _engineName = "GraphiteMergeTree";
        _engineArgs = [configSection];
        return this;
    }

    // Log family engines
    public MigrationTableBuilder Log() { _engineName = "Log"; _engineArgs = null; return this; }
    public MigrationTableBuilder StripeLog() { _engineName = "StripeLog"; _engineArgs = null; return this; }
    public MigrationTableBuilder TinyLog() { _engineName = "TinyLog"; _engineArgs = null; return this; }

    // Special engines
    public MigrationTableBuilder Memory() { _engineName = "Memory"; _engineArgs = null; return this; }
    public MigrationTableBuilder Null() { _engineName = "Null"; _engineArgs = null; return this; }
    public MigrationTableBuilder SetEngine() { _engineName = "Set"; _engineArgs = null; return this; }
    public MigrationTableBuilder EmbeddedRocksDB(int? ttl = null)
    {
        _engineName = "EmbeddedRocksDB";
        _engineArgs = ttl.HasValue ? [ttl.Value.ToString()] : null;
        return this;
    }

    // Utility engines
    public MigrationTableBuilder Buffer(string database, string table, int numLayers, int minTime, int maxTime, int minRows, int maxRows, int minBytes, int maxBytes)
    {
        _engineName = "Buffer";
        _engineArgs = [database, table, numLayers.ToString(), minTime.ToString(), maxTime.ToString(), minRows.ToString(), maxRows.ToString(), minBytes.ToString(), maxBytes.ToString()];
        return this;
    }
    public MigrationTableBuilder Distributed(string cluster, string database, string table, string? shardingKey = null)
    {
        _engineName = "Distributed";
        _engineArgs = shardingKey is not null ? [cluster, database, table, shardingKey] : [cluster, database, table];
        return this;
    }
    public MigrationTableBuilder Merge(string database, string tableNameRegex)
    {
        _engineName = "Merge";
        _engineArgs = [database, tableNameRegex];
        return this;
    }
    public MigrationTableBuilder File(string format)
    {
        _engineName = "File";
        _engineArgs = [format];
        return this;
    }
    public MigrationTableBuilder Join(string strictness, string type, params string[] keys)
    {
        _engineName = "Join";
        _engineArgs = [strictness, type, .. keys];
        return this;
    }
    public MigrationTableBuilder GenerateRandom(int? randomSeed = null, int? maxStringLength = null, int? maxArrayLength = null)
    {
        _engineName = "GenerateRandom";
        var args = new List<string>();
        if (randomSeed.HasValue) args.Add(randomSeed.Value.ToString());
        if (maxStringLength.HasValue) args.Add(maxStringLength.Value.ToString());
        if (maxArrayLength.HasValue) args.Add(maxArrayLength.Value.ToString());
        _engineArgs = args.Count > 0 ? args : null;
        return this;
    }
    public MigrationTableBuilder KeeperMap(string rootPath, int? keysLimit = null)
    {
        _engineName = "KeeperMap";
        _engineArgs = keysLimit.HasValue ? [rootPath, keysLimit.Value.ToString()] : [rootPath];
        return this;
    }
    public MigrationTableBuilder Url(string url, string format)
    {
        _engineName = "URL";
        _engineArgs = [url, format];
        return this;
    }

    // Replicated MergeTree family engines
    public MigrationTableBuilder ReplicatedMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _cluster = cluster; return this; }

    public MigrationTableBuilder ReplicatedReplacingMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null, params string[] args)
    { _engineName = "ReplicatedReplacingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); if (args.Length > 0) _engineArgs.AddRange(args); _cluster = cluster; return this; }

    public MigrationTableBuilder ReplicatedSummingMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null, params string[] args)
    { _engineName = "ReplicatedSummingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); if (args.Length > 0) _engineArgs.AddRange(args); _cluster = cluster; return this; }

    public MigrationTableBuilder ReplicatedAggregatingMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedAggregatingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _cluster = cluster; return this; }

    public MigrationTableBuilder ReplicatedCollapsingMergeTree(string signColumn, string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedCollapsingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _engineArgs.Add(signColumn); _cluster = cluster; return this; }

    public MigrationTableBuilder ReplicatedVersionedCollapsingMergeTree(string signColumn, string versionColumn, string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedVersionedCollapsingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _engineArgs.Add(signColumn); _engineArgs.Add(versionColumn); _cluster = cluster; return this; }

    public MigrationTableBuilder ReplicatedGraphiteMergeTree(string configSection, string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedGraphiteMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _engineArgs.Add(configSection); _cluster = cluster; return this; }

    private static List<string> BuildReplicatedArgs(string? zooPath, string? replicaName) =>
        [zooPath ?? "/clickhouse/tables/{shard}/{database}/{table}", replicaName ?? "{replica}"];

    // Structured engine overload
    public MigrationTableBuilder Engine(string engineName, string firstArg, params string[] moreArgs)
    {
        _engineName = engineName;
        _engineArgs = [firstArg, .. moreArgs];
        return this;
    }

    public MigrationTableBuilder OrderBy(params string[] columns) { _orderBy = [.. columns]; return this; }
    public MigrationTableBuilder PartitionBy(params string[] expressions) { _partitionBy = [.. expressions]; return this; }
    public MigrationTableBuilder PrimaryKey(string key) { _primaryKey = key; return this; }
    public MigrationTableBuilder Ttl(string expression, string? action = null) { _ttls.Add(new TtlClause(expression, action)); return this; }
    public MigrationTableBuilder Setting(string key, string value) { _settings[key] = value; return this; }
    public MigrationTableBuilder Index(string name, string expression, string type, int granularity)
    {
        _indexes.Add(new SkippingIndexDef(name, expression, type, granularity));
        return this;
    }
    public MigrationTableBuilder Projection(string name, string selectQuery)
    {
        _projections.Add(new ProjectionDef(name, selectQuery));
        return this;
    }

    internal TableSchema Build()
    {
        return new TableSchema(
            _name,
            _columns,
            new EngineSchema(
                _engineName,
                _engineArgs,
                _orderBy ?? [],
                _partitionBy,
                _primaryKey,
                null,
                _ttls.Count > 0 ? _ttls : null,
                _settings.Count > 0 ? _settings : null
            ),
            _indexes,
            _projections,
            OnCluster: _cluster
        );
    }
}
