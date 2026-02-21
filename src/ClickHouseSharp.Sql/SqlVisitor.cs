namespace ClickHouseSharp.Sql;

public abstract class SqlVisitor<T>
{
    public T Visit(SqlNode node) => node switch
    {
        CreateTableNode n => VisitCreateTable(n),
        AlterTableNode n => VisitAlterTable(n),
        DropTableNode n => VisitDropTable(n),
        RawSqlNode n => VisitRawSql(n),
        ColumnDefNode n => VisitColumnDef(n),
        CreateMaterializedViewNode n => VisitCreateMaterializedView(n),
        DropMaterializedViewNode n => VisitDropMaterializedView(n),
        AlterMaterializedViewQueryNode n => VisitAlterMaterializedViewQuery(n),
        CreateDictionaryNode n => VisitCreateDictionary(n),
        DropDictionaryNode n => VisitDropDictionary(n),
        SelectQueryNode n => VisitSelectQuery(n),
        SetOperationQueryNode n => VisitSetOperationQuery(n),
        InsertSelectNode n => VisitInsertSelect(n),
        _ => throw new NotSupportedException($"Unknown SQL node: {node.GetType().Name}")
    };

    protected abstract T VisitCreateTable(CreateTableNode node);
    protected abstract T VisitAlterTable(AlterTableNode node);
    protected abstract T VisitDropTable(DropTableNode node);
    protected abstract T VisitRawSql(RawSqlNode node);
    protected abstract T VisitColumnDef(ColumnDefNode node);
    protected abstract T VisitCreateMaterializedView(CreateMaterializedViewNode node);
    protected abstract T VisitDropMaterializedView(DropMaterializedViewNode node);
    protected abstract T VisitAlterMaterializedViewQuery(AlterMaterializedViewQueryNode node);
    protected abstract T VisitCreateDictionary(CreateDictionaryNode node);
    protected abstract T VisitDropDictionary(DropDictionaryNode node);
    protected abstract T VisitSelectQuery(SelectQueryNode node);
    protected abstract T VisitSetOperationQuery(SetOperationQueryNode node);
    protected abstract T VisitInsertSelect(InsertSelectNode node);
}
