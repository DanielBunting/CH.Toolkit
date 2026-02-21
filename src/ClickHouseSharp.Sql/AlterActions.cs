namespace ClickHouseSharp.Sql;

public abstract record AlterAction;

public sealed record AddColumnAction(ColumnDefNode Column, string? After = null) : AlterAction;
public sealed record DropColumnAction(string ColumnName) : AlterAction;
public sealed record ModifyColumnAction(ColumnDefNode Column) : AlterAction;
public sealed record RenameColumnAction(string OldName, string NewName) : AlterAction;
public sealed record ModifyOrderByAction(IReadOnlyList<string> OrderBy) : AlterAction;
public sealed record ModifyTtlAction(IReadOnlyList<TtlClause> Ttl) : AlterAction;
public sealed record AddIndexAction(SkippingIndexDef Index) : AlterAction;
public sealed record DropIndexAction(string IndexName) : AlterAction;
public sealed record AddProjectionAction(ProjectionDef Projection) : AlterAction;
public sealed record DropProjectionAction(string ProjectionName) : AlterAction;
public sealed record ModifySettingAction(string Key, string Value) : AlterAction;
public sealed record ResetSettingAction(string Key) : AlterAction;
public sealed record CommentColumnAction(string ColumnName, string Comment) : AlterAction;
public sealed record CommentTableAction(string Comment) : AlterAction;
