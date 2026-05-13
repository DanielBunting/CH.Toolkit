using System.Security.Cryptography;
using System.Text;
using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using CH.Toolkit.Migrations.Diff;

namespace CH.Toolkit.Migrations.Runner;

/// <summary>
/// Stateless helpers shared between migration runners. Extracted from the original
/// <c>MigrationRunner</c> so that the stepwise runner can compile and checksum operations
/// without depending on the legacy runner type.
/// </summary>
internal static class MigrationOperationCompiler
{
    /// <summary>
    /// Computes a stable SHA256 checksum over a migration's operation list. Used to detect
    /// when a migration's body has changed since it was applied.
    /// </summary>
    public static string ComputeChecksum(MigrationBase migration)
    {
        var builder = new MigrationBuilder();
        migration.Migrate(builder);

        var sb = new StringBuilder();
        foreach (var op in builder.Operations)
            sb.AppendLine(op.ToString());

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>
    /// Compiles a single <see cref="SchemaOperation"/> to one or more rendered SQL strings.
    /// Custom operation handlers (from <see cref="MigrationRunnerOptions.CustomOperationHandlers"/>)
    /// are checked first; if no handler matches, the built-in switch dispatches to the appropriate
    /// <see cref="DdlCompiler"/> method and the result is rendered.
    /// </summary>
    public static IReadOnlyList<string> CompileToSql(
        SchemaOperation op,
        DdlCompiler compiler,
        ClickHouseSqlRenderer renderer,
        string database,
        IReadOnlyList<ICustomOperationHandler> customHandlers)
    {
        // Check custom handlers first
        foreach (var handler in customHandlers)
        {
            if (handler.CanHandle(op))
                return handler.CompileSql(op, database);
        }

        var nodes = CompileOperation(op, compiler, database);
        return nodes.Select(renderer.Render).ToList();
    }

    /// <summary>
    /// Built-in compilation switch from <see cref="SchemaOperation"/> to <see cref="SqlNode"/>.
    /// Mirrors the body that previously lived as a private static on the legacy runner.
    /// </summary>
    public static IReadOnlyList<SqlNode> CompileOperation(SchemaOperation op, DdlCompiler compiler, string database)
    {
        return op switch
        {
            CreateTableOp create => [compiler.CompileCreateTable(create.Table, database)],
            DropTableOp drop => [compiler.CompileDrop(database, drop.TableName)],
            AddColumnOp add => [compiler.CompileAlter(database, add.TableName,
                [new AddColumnAction(new ColumnDefNode(add.Column.Name, add.Column.Type, add.Column.Default, add.Column.Comment, add.Column.Codec, add.Column.TtlExpression))])],
            DropColumnOp drop => [compiler.CompileAlter(database, drop.TableName,
                [new DropColumnAction(drop.ColumnName)])],
            AlterColumnOp alter => [compiler.CompileAlter(database, alter.TableName,
                [new ModifyColumnAction(new ColumnDefNode(alter.NewColumn.Name, alter.NewColumn.Type,
                    alter.NewColumn.Default, alter.NewColumn.Comment, alter.NewColumn.Codec, alter.NewColumn.TtlExpression))])],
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
            CreateDictionaryOp createDict => [compiler.CompileCreateDictionary(createDict.Dictionary, database,
                orReplace: true)],
            DropDictionaryOp dropDict => [compiler.CompileDropDictionary(database, dropDict.DictionaryName)],
            ModifyColumnCommentOp commentCol => [compiler.CompileAlter(database, commentCol.TableName,
                [new CommentColumnAction(commentCol.ColumnName, commentCol.Comment ?? "")])],
            ModifyTableCommentOp commentTbl => [compiler.CompileAlter(database, commentTbl.TableName,
                [new CommentTableAction(commentTbl.Comment ?? "")])],
            UnsupportedEngineChangeOp unsupported => throw new NotSupportedException(
                $"Cannot alter {unsupported.Field} on table '{unsupported.TableName}' " +
                $"(current: '{unsupported.Current}', desired: '{unsupported.Desired}'). " +
                "This change requires a manual table rebuild."),
            RawSqlOp raw => [new RawSqlNode(raw.Sql)],
            _ => []
        };
    }
}
