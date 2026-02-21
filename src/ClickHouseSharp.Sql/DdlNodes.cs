namespace ClickHouseSharp.Sql;

public sealed record CreateTableNode(
    string Database,
    string Table,
    IReadOnlyList<ColumnDefNode> Columns,
    EngineClause Engine,
    bool IfNotExists = false,
    string? OnCluster = null,
    IReadOnlyList<SkippingIndexDef>? Indexes = null,
    IReadOnlyList<ProjectionDef>? Projections = null,
    string? Comment = null
) : SqlNode;

public sealed record AlterTableNode(
    string Database,
    string Table,
    IReadOnlyList<AlterAction> Actions,
    string? OnCluster = null
) : SqlNode;

public sealed record DropTableNode(
    string Database,
    string Table,
    bool IfExists = true,
    string? OnCluster = null
) : SqlNode;

public sealed record RawSqlNode(string Sql) : SqlNode;

public sealed record CreateMaterializedViewNode(
    string Database,
    string ViewName,
    string SelectQuery,
    string? TargetTable = null,
    EngineClause? Engine = null,
    IReadOnlyList<ColumnDefNode>? Columns = null,
    bool IfNotExists = false,
    string? OnCluster = null,
    string? Comment = null,
    bool Populate = false
) : SqlNode;

public sealed record DropMaterializedViewNode(
    string Database,
    string ViewName,
    bool IfExists = true,
    string? OnCluster = null
) : SqlNode;

public sealed record AlterMaterializedViewQueryNode(
    string Database,
    string ViewName,
    string NewSelectQuery,
    string? OnCluster = null
) : SqlNode;

public sealed record DictionaryAttributeNode(
    string Name,
    string TypeSql,
    string? DefaultExpression = null,
    bool IsInjective = false,
    bool IsHierarchical = false
);

public sealed record CreateDictionaryNode(
    string Database,
    string DictionaryName,
    IReadOnlyList<string> PrimaryKeys,
    IReadOnlyList<DictionaryAttributeNode> Attributes,
    string SourceType,
    IReadOnlyDictionary<string, string> SourceSettings,
    string LayoutType,
    IReadOnlyDictionary<string, string>? LayoutParameters,
    int LifetimeMin,
    int LifetimeMax,
    bool IfNotExists = false,
    bool OrReplace = false,
    string? OnCluster = null,
    string? Comment = null
) : SqlNode;

public sealed record DropDictionaryNode(
    string Database,
    string DictionaryName,
    bool IfExists = true,
    string? OnCluster = null
) : SqlNode;

// ── INSERT...SELECT ──

public sealed record InsertSelectNode(
    string? Database,
    string Table,
    IReadOnlyList<string>? Columns,
    SqlNode Query  // SelectQueryNode or SetOperationQueryNode
) : SqlNode
{
    public bool Equals(InsertSelectNode? other) =>
        other is not null &&
        Database == other.Database &&
        Table == other.Table &&
        Equals(Query, other.Query) &&
        (Columns is null ? other.Columns is null : other.Columns is not null && Columns.SequenceEqual(other.Columns));

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Database);
        hash.Add(Table);
        hash.Add(Query);
        if (Columns is not null)
            foreach (var c in Columns) hash.Add(c);
        return hash.ToHashCode();
    }
}
