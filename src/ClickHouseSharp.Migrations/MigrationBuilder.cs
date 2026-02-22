using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;
using ClickHouseSharp.Migrations.Diff;

namespace ClickHouseSharp.Migrations;

/// <summary>
/// Provides a fluent API for defining schema operations within a migration.
/// </summary>
public class MigrationBuilder
{
    internal List<SchemaOperation> Operations { get; } = [];

    /// <summary>
    /// Creates a new table with the specified name and column configuration.
    /// </summary>
    /// <param name="name">The table name.</param>
    /// <param name="configure">Action to configure the table columns and engine.</param>
    /// <returns>The table builder for further configuration.</returns>
    public MigrationTableBuilder CreateTable(string name, Action<MigrationTableBuilder> configure)
    {
        var tableBuilder = new MigrationTableBuilder(name);
        configure(tableBuilder);
        Operations.Add(new CreateTableOp(tableBuilder.Build()));
        return tableBuilder;
    }

    /// <summary>
    /// Drops the specified table.
    /// </summary>
    /// <param name="name">The table name to drop.</param>
    public void DropTable(string name) =>
        Operations.Add(new DropTableOp(name));

    /// <summary>
    /// Adds a column to an existing table.
    /// </summary>
    /// <param name="table">The target table name.</param>
    /// <param name="name">The column name.</param>
    /// <param name="type">The ClickHouse type as a string (e.g. "UInt64").</param>
    /// <param name="configure">Optional action to set default, comment, or codec.</param>
    public void AddColumn(string table, string name, string type, Action<MigrationColumnBuilder>? configure = null)
    {
        var colBuilder = new MigrationColumnBuilder();
        configure?.Invoke(colBuilder);
        var chType = ClickHouseTypeParser.Parse(type);
        Operations.Add(new AddColumnOp(table,
            new ColumnSchema(name, chType, colBuilder.DefaultValue, colBuilder.Comment, colBuilder.Codec)));
    }

    /// <summary>
    /// Drops a column from an existing table.
    /// </summary>
    /// <param name="table">The target table name.</param>
    /// <param name="name">The column name to drop.</param>
    public void DropColumn(string table, string name) =>
        Operations.Add(new DropColumnOp(table, name));

    /// <summary>
    /// Changes the type of an existing column.
    /// </summary>
    /// <param name="table">The target table name.</param>
    /// <param name="name">The column name to alter.</param>
    /// <param name="newType">The new ClickHouse type as a string.</param>
    public void AlterColumn(string table, string name, string newType) =>
        Operations.Add(new AlterColumnOp(table,
            new ColumnSchema(name, new ChString()), // placeholder old
            new ColumnSchema(name, ClickHouseTypeParser.Parse(newType))));

    /// <summary>
    /// Renames a column.
    /// </summary>
    /// <param name="table">The target table name.</param>
    /// <param name="oldName">The current column name.</param>
    /// <param name="newName">The new column name.</param>
    public void RenameColumn(string table, string oldName, string newName) =>
        Operations.Add(new RenameColumnOp(table, oldName, newName));

    /// <summary>
    /// Adds a skipping index to a table.
    /// </summary>
    /// <param name="table">The target table name.</param>
    /// <param name="name">The index name.</param>
    /// <param name="expression">The index expression.</param>
    /// <param name="type">The index type (e.g. "minmax", "set").</param>
    /// <param name="granularity">The index granularity.</param>
    public void AddIndex(string table, string name, string expression, string type, int granularity) =>
        Operations.Add(new AddIndexOp(table, new SkippingIndexDef(name, expression, type, granularity)));

    /// <summary>
    /// Drops a skipping index from a table.
    /// </summary>
    /// <param name="table">The target table name.</param>
    /// <param name="name">The index name to drop.</param>
    public void DropIndex(string table, string name) =>
        Operations.Add(new DropIndexOp(table, name));

    /// <summary>
    /// Adds a projection to a table.
    /// </summary>
    /// <param name="table">The target table name.</param>
    /// <param name="name">The projection name.</param>
    /// <param name="selectQuery">The SELECT query defining the projection.</param>
    public void AddProjection(string table, string name, string selectQuery) =>
        Operations.Add(new AddProjectionOp(table, new ProjectionDef(name, selectQuery)));

    /// <summary>
    /// Drops a projection from a table.
    /// </summary>
    /// <param name="table">The target table name.</param>
    /// <param name="name">The projection name to drop.</param>
    public void DropProjection(string table, string name) =>
        Operations.Add(new DropProjectionOp(table, name));

    /// <summary>
    /// Creates a materialized view.
    /// </summary>
    /// <param name="name">The materialized view name.</param>
    /// <param name="selectQuery">The SELECT query for the view.</param>
    /// <param name="configure">Optional action to configure engine, target table, and other options.</param>
    public void CreateMaterializedView(
        string name, string selectQuery,
        Action<MigrationMaterializedViewBuilder>? configure = null)
    {
        var mvBuilder = new MigrationMaterializedViewBuilder(name, selectQuery);
        configure?.Invoke(mvBuilder);
        Operations.Add(new CreateMaterializedViewOp(mvBuilder.Build()));
    }

    /// <summary>
    /// Drops a materialized view.
    /// </summary>
    /// <param name="name">The materialized view name to drop.</param>
    public void DropMaterializedView(string name) =>
        Operations.Add(new DropMaterializedViewOp(name));

    /// <summary>
    /// Creates a dictionary.
    /// </summary>
    /// <param name="name">The dictionary name.</param>
    /// <param name="configure">Action to configure attributes, source, layout, and lifetime.</param>
    public void CreateDictionary(string name, Action<MigrationDictionaryBuilder> configure)
    {
        var dictBuilder = new MigrationDictionaryBuilder(name);
        configure(dictBuilder);
        Operations.Add(new CreateDictionaryOp(dictBuilder.Build()));
    }

    /// <summary>
    /// Drops a dictionary.
    /// </summary>
    /// <param name="name">The dictionary name to drop.</param>
    public void DropDictionary(string name) =>
        Operations.Add(new DropDictionaryOp(name));

    /// <summary>
    /// Executes raw SQL as part of the migration.
    /// </summary>
    /// <param name="rawSql">The SQL statement to execute.</param>
    public void Sql(string rawSql) =>
        Operations.Add(new RawSqlOp(rawSql));

    /// <summary>
    /// Adds a custom schema operation.
    /// </summary>
    /// <param name="operation">The schema operation to add.</param>
    public void Custom(SchemaOperation operation) =>
        Operations.Add(operation);
}

public class MigrationColumnBuilder
{
    internal ColumnDefault? DefaultValue { get; private set; }
    internal string? Comment { get; private set; }
    internal string? Codec { get; private set; }

    public MigrationColumnBuilder Default(string expression)
    {
        DefaultValue = new ColumnDefault(ColumnDefaultKind.Default, expression);
        return this;
    }

    public MigrationColumnBuilder SetComment(string comment)
    {
        Comment = comment;
        return this;
    }

    public MigrationColumnBuilder SetCodec(string codec)
    {
        Codec = codec;
        return this;
    }
}

public class MigrationDictionaryBuilder
{
    private readonly string _name;
    private readonly List<string> _primaryKeys = [];
    private readonly List<DictionaryAttribute> _attributes = [];
    private string _sourceType = "CLICKHOUSE";
    private Dictionary<string, string> _sourceSettings = new();
    private string _layoutType = "FLAT";
    private Dictionary<string, string>? _layoutParameters;
    private int _lifetimeMin;
    private int _lifetimeMax = 300;
    private string? _comment;

    internal MigrationDictionaryBuilder(string name) => _name = name;

    public MigrationDictionaryBuilder PrimaryKey(string keyColumn)
    { _primaryKeys.Add(keyColumn); return this; }

    public MigrationDictionaryBuilder Attribute(string name, string type, string? defaultExpression = null, bool isInjective = false, bool isHierarchical = false)
    {
        _attributes.Add(new DictionaryAttribute(name, ClickHouseTypeParser.Parse(type), defaultExpression, isInjective, isHierarchical));
        return this;
    }

    public MigrationDictionaryBuilder Source(string type, Dictionary<string, string> settings)
    { _sourceType = type; _sourceSettings = settings; return this; }

    public MigrationDictionaryBuilder SourceClickHouse(string db, string table,
        string host = "localhost", string port = "9000",
        string? user = null, string? password = null)
    {
        _sourceType = "CLICKHOUSE";
        _sourceSettings = new Dictionary<string, string>
        {
            ["HOST"] = host, ["PORT"] = port, ["DB"] = db, ["TABLE"] = table
        };
        if (user is not null) _sourceSettings["USER"] = user;
        if (password is not null) _sourceSettings["PASSWORD"] = password;
        return this;
    }

    public MigrationDictionaryBuilder Layout(string type, Dictionary<string, string>? parameters = null)
    { _layoutType = type; _layoutParameters = parameters; return this; }

    public MigrationDictionaryBuilder Flat()
    { _layoutType = "FLAT"; _layoutParameters = null; return this; }

    public MigrationDictionaryBuilder Hashed()
    { _layoutType = "HASHED"; _layoutParameters = null; return this; }

    public MigrationDictionaryBuilder Cache(int sizeInCells = 10000)
    { _layoutType = "CACHE"; _layoutParameters = new Dictionary<string, string> { ["SIZE_IN_CELLS"] = sizeInCells.ToString() }; return this; }

    public MigrationDictionaryBuilder ComplexKeyHashed()
    { _layoutType = "COMPLEX_KEY_HASHED"; _layoutParameters = null; return this; }

    public MigrationDictionaryBuilder Lifetime(int min, int max)
    { _lifetimeMin = min; _lifetimeMax = max; return this; }

    public MigrationDictionaryBuilder Comment(string comment)
    { _comment = comment; return this; }

    internal DictionarySchema Build()
    {
        return new DictionarySchema(
            _name,
            _primaryKeys,
            _attributes,
            new DictionarySourceConfig(_sourceType, _sourceSettings),
            new DictionaryLayout(_layoutType, _layoutParameters),
            new DictionaryLifetime(_lifetimeMin, _lifetimeMax),
            _comment
        );
    }
}

public class MigrationMaterializedViewBuilder
{
    private readonly string _name;
    private readonly string _selectQuery;
    private string? _targetTable;
    private string? _engineName;
    private List<string>? _engineArgs;
    private List<string>? _orderBy;
    private List<string>? _partitionBy;
    private readonly Dictionary<string, string> _settings = new();
    private string? _comment;
    private bool _populate;
    private string? _cluster;

    internal MigrationMaterializedViewBuilder(string name, string selectQuery)
    {
        _name = name;
        _selectQuery = selectQuery;
    }

    public MigrationMaterializedViewBuilder ToTable(string targetTable)
    { _targetTable = targetTable; return this; }

    // MergeTree family engines
    public MigrationMaterializedViewBuilder MergeTree()
    { _engineName = "MergeTree"; _engineArgs = null; return this; }

    public MigrationMaterializedViewBuilder ReplacingMergeTree(params string[] args)
    { _engineName = "ReplacingMergeTree"; _engineArgs = args.Length > 0 ? [.. args] : null; return this; }

    public MigrationMaterializedViewBuilder SummingMergeTree(params string[] args)
    { _engineName = "SummingMergeTree"; _engineArgs = args.Length > 0 ? [.. args] : null; return this; }

    public MigrationMaterializedViewBuilder AggregatingMergeTree()
    { _engineName = "AggregatingMergeTree"; _engineArgs = null; return this; }

    public MigrationMaterializedViewBuilder CollapsingMergeTree(string signColumn)
    { _engineName = "CollapsingMergeTree"; _engineArgs = [signColumn]; return this; }

    public MigrationMaterializedViewBuilder VersionedCollapsingMergeTree(string signColumn, string versionColumn)
    { _engineName = "VersionedCollapsingMergeTree"; _engineArgs = [signColumn, versionColumn]; return this; }

    public MigrationMaterializedViewBuilder GraphiteMergeTree(string configSection)
    { _engineName = "GraphiteMergeTree"; _engineArgs = [configSection]; return this; }

    // Special engines
    public MigrationMaterializedViewBuilder Memory()
    { _engineName = "Memory"; _engineArgs = null; return this; }

    public MigrationMaterializedViewBuilder Null()
    { _engineName = "Null"; _engineArgs = null; return this; }

    // Replicated MergeTree family engines
    public MigrationMaterializedViewBuilder ReplicatedMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _cluster = cluster; return this; }

    public MigrationMaterializedViewBuilder ReplicatedReplacingMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null, params string[] args)
    { _engineName = "ReplicatedReplacingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); if (args.Length > 0) _engineArgs.AddRange(args); _cluster = cluster; return this; }

    public MigrationMaterializedViewBuilder ReplicatedSummingMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null, params string[] args)
    { _engineName = "ReplicatedSummingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); if (args.Length > 0) _engineArgs.AddRange(args); _cluster = cluster; return this; }

    public MigrationMaterializedViewBuilder ReplicatedAggregatingMergeTree(string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedAggregatingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _cluster = cluster; return this; }

    public MigrationMaterializedViewBuilder ReplicatedCollapsingMergeTree(string signColumn, string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedCollapsingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _engineArgs.Add(signColumn); _cluster = cluster; return this; }

    public MigrationMaterializedViewBuilder ReplicatedVersionedCollapsingMergeTree(string signColumn, string versionColumn, string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedVersionedCollapsingMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _engineArgs.Add(signColumn); _engineArgs.Add(versionColumn); _cluster = cluster; return this; }

    public MigrationMaterializedViewBuilder ReplicatedGraphiteMergeTree(string configSection, string? zooPath = null, string? replicaName = null, string? cluster = null)
    { _engineName = "ReplicatedGraphiteMergeTree"; _engineArgs = BuildReplicatedArgs(zooPath, replicaName); _engineArgs.Add(configSection); _cluster = cluster; return this; }

    private static List<string> BuildReplicatedArgs(string? zooPath, string? replicaName) =>
        [zooPath ?? "/clickhouse/tables/{shard}/{database}/{table}", replicaName ?? "{replica}"];

    // Structured engine overload
    public MigrationMaterializedViewBuilder Engine(string engineName, string firstArg, params string[] moreArgs)
    {
        _engineName = engineName;
        _engineArgs = [firstArg, .. moreArgs];
        return this;
    }

    // Raw engine name (backward-compatible, no args)
    public MigrationMaterializedViewBuilder Engine(string engine)
    { _engineName = engine; _engineArgs = null; return this; }

    public MigrationMaterializedViewBuilder OrderBy(params string[] columns)
    { _orderBy = columns.ToList(); return this; }

    public MigrationMaterializedViewBuilder PartitionBy(params string[] columns)
    { _partitionBy = columns.ToList(); return this; }

    public MigrationMaterializedViewBuilder Setting(string key, string value)
    { _settings[key] = value; return this; }

    public MigrationMaterializedViewBuilder Comment(string comment)
    { _comment = comment; return this; }

    public MigrationMaterializedViewBuilder Populate()
    { _populate = true; return this; }

    internal MaterializedViewSchema Build()
    {
        if (_engineName is null)
        {
            return new MaterializedViewSchema(
                _name, _selectQuery, _targetTable, null,
                Comment: _comment, Populate: _populate);
        }

        EngineSchema engine = new(
            _engineName,
            _engineArgs,
            _orderBy ?? [],
            _partitionBy,
            Settings: _settings.Count > 0 ? _settings : null);

        return new MaterializedViewSchema(
            _name, _selectQuery, _targetTable, engine,
            Comment: _comment, Populate: _populate, OnCluster: _cluster);
    }
}
