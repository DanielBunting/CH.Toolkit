using ClickHouseSharp.Sql;

namespace ClickHouseSharp.Schema;

public class DdlCompiler
{
    private readonly DdlOptions _options;

    public DdlCompiler(DdlOptions? options = null)
    {
        _options = options ?? new DdlOptions();
    }

    public CreateTableNode CompileCreateTable(TableSchema table, string database)
    {
        var columns = table.Columns.Select(c => new ColumnDefNode(
            c.Name,
            c.Type,
            c.Default,
            c.Comment,
            c.Codec,
            c.TtlExpression
        )).ToList();

        var engineClause = new EngineClause(
            table.Engine.EngineName,
            table.Engine.EngineArgs,
            table.Engine.OrderBy,
            table.Engine.PartitionBy,
            table.Engine.PrimaryKey,
            table.Engine.SampleBy,
            table.Engine.Settings?.Select(kv => $"{kv.Key} = {kv.Value}").ToList(),
            table.Engine.Ttl
        );

        return new CreateTableNode(
            Database: database,
            Table: table.Name,
            Columns: columns,
            Engine: engineClause,
            IfNotExists: _options.UseIfExists,
            OnCluster: table.OnCluster ?? _options.ClusterName,
            Indexes: table.Indexes,
            Projections: table.Projections,
            Comment: table.Comment
        );
    }

    public IReadOnlyList<CreateTableNode> CompileCreateDatabase(DatabaseSchema db)
    {
        return db.Tables.Select(t => CompileCreateTable(t, db.Name)).ToList();
    }

    public AlterTableNode CompileAlter(string database, string table, IReadOnlyList<AlterAction> actions)
    {
        return new AlterTableNode(
            Database: database,
            Table: table,
            Actions: actions,
            OnCluster: _options.ClusterName
        );
    }

    public DropTableNode CompileDrop(string database, string table)
    {
        return new DropTableNode(
            Database: database,
            Table: table,
            IfExists: _options.UseIfExists,
            OnCluster: _options.ClusterName
        );
    }

    public CreateMaterializedViewNode CompileCreateMaterializedView(
        MaterializedViewSchema mv, string database)
    {
        var columns = mv.Columns?.Select(c => new ColumnDefNode(
            c.Name, c.Type, c.Default, c.Comment, c.Codec, c.TtlExpression
        )).ToList();

        EngineClause? engineClause = null;
        if (mv.Engine is not null)
        {
            engineClause = new EngineClause(
                EngineName: mv.Engine.EngineName,
                EngineArgs: mv.Engine.EngineArgs,
                OrderBy: mv.Engine.OrderBy,
                PartitionBy: mv.Engine.PartitionBy,
                PrimaryKey: mv.Engine.PrimaryKey,
                SampleBy: mv.Engine.SampleBy,
                Settings: mv.Engine.Settings?.Select(kv => $"{kv.Key} = {kv.Value}").ToList(),
                Ttl: mv.Engine.Ttl
            );
        }

        return new CreateMaterializedViewNode(
            Database: database,
            ViewName: mv.Name,
            SelectQuery: mv.SelectQuery,
            TargetTable: mv.TargetTable,
            Engine: engineClause,
            Columns: columns,
            IfNotExists: _options.UseIfExists,
            OnCluster: mv.OnCluster ?? _options.ClusterName,
            Comment: mv.Comment,
            Populate: mv.Populate
        );
    }

    public DropMaterializedViewNode CompileDropMaterializedView(string database, string viewName)
    {
        return new DropMaterializedViewNode(
            Database: database,
            ViewName: viewName,
            IfExists: _options.UseIfExists,
            OnCluster: _options.ClusterName
        );
    }

    public AlterMaterializedViewQueryNode CompileAlterMaterializedViewQuery(
        string database, string viewName, string newSelectQuery)
    {
        return new AlterMaterializedViewQueryNode(
            Database: database,
            ViewName: viewName,
            NewSelectQuery: newSelectQuery,
            OnCluster: _options.ClusterName
        );
    }

    public CreateDictionaryNode CompileCreateDictionary(
        DictionarySchema dict, string database, bool orReplace = false)
    {
        var attributes = dict.Attributes.Select(a => new DictionaryAttributeNode(
            a.Name, a.Type.ToSql(), a.DefaultExpression, a.IsInjective, a.IsHierarchical
        )).ToList();

        return new CreateDictionaryNode(
            Database: database,
            DictionaryName: dict.Name,
            PrimaryKeys: dict.PrimaryKeys,
            Attributes: attributes,
            SourceType: dict.Source.Type,
            SourceSettings: dict.Source.Settings,
            LayoutType: dict.Layout.Type,
            LayoutParameters: dict.Layout.Parameters,
            LifetimeMin: dict.Lifetime.Min,
            LifetimeMax: dict.Lifetime.Max,
            IfNotExists: _options.UseIfExists && !orReplace,
            OrReplace: orReplace,
            OnCluster: _options.ClusterName,
            Comment: dict.Comment
        );
    }

    public DropDictionaryNode CompileDropDictionary(string database, string dictionaryName)
    {
        return new DropDictionaryNode(
            Database: database,
            DictionaryName: dictionaryName,
            IfExists: _options.UseIfExists,
            OnCluster: _options.ClusterName
        );
    }
}
