using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;

namespace ClickHouseSharp.Migrations.Diff;

public abstract record SchemaOperation;

// Table operations
public sealed record CreateTableOp(TableSchema Table) : SchemaOperation;
public sealed record DropTableOp(string TableName) : SchemaOperation;

// Column operations
public sealed record AddColumnOp(string TableName, ColumnSchema Column, string? After = null) : SchemaOperation;
public sealed record DropColumnOp(string TableName, string ColumnName) : SchemaOperation;
public sealed record AlterColumnOp(string TableName, ColumnSchema OldColumn, ColumnSchema NewColumn) : SchemaOperation;
public sealed record RenameColumnOp(string TableName, string OldName, string NewName) : SchemaOperation;

// Index operations
public sealed record AddIndexOp(string TableName, SkippingIndexDef Index) : SchemaOperation;
public sealed record DropIndexOp(string TableName, string IndexName) : SchemaOperation;

// Projection operations
public sealed record AddProjectionOp(string TableName, ProjectionDef Projection) : SchemaOperation;
public sealed record DropProjectionOp(string TableName, string ProjectionName) : SchemaOperation;

// Order/TTL/settings
public sealed record ModifyOrderByOp(string TableName, IReadOnlyList<string> NewOrderBy) : SchemaOperation;
public sealed record ModifyTtlOp(string TableName, IReadOnlyList<TtlClause> NewTtl) : SchemaOperation;
public sealed record ModifySettingOp(string TableName, string Key, string Value) : SchemaOperation;
public sealed record ResetSettingOp(string TableName, string Key) : SchemaOperation;

// Comment operations
public sealed record ModifyTableCommentOp(string TableName, string? Comment) : SchemaOperation;
public sealed record ModifyColumnCommentOp(string TableName, string ColumnName, string? Comment) : SchemaOperation;

// Materialized view operations
public sealed record CreateMaterializedViewOp(MaterializedViewSchema View) : SchemaOperation;
public sealed record DropMaterializedViewOp(string ViewName) : SchemaOperation;
public sealed record AlterMaterializedViewOp(
    string ViewName,
    MaterializedViewSchema OldView,
    MaterializedViewSchema NewView
) : SchemaOperation;

// Dictionary operations
public sealed record CreateDictionaryOp(DictionarySchema Dictionary) : SchemaOperation;
public sealed record DropDictionaryOp(string DictionaryName) : SchemaOperation;

// Engine changes that require manual intervention
public sealed record UnsupportedEngineChangeOp(string TableName, string Field, string? Current, string? Desired) : SchemaOperation;

// Raw SQL
public sealed record RawSqlOp(string Sql) : SchemaOperation;
