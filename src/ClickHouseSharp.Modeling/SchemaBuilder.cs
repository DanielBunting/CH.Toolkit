using ClickHouseSharp.Schema;
using ClickHouseSharp.Types;

namespace ClickHouseSharp.Modeling;

public class SchemaBuilder
{
    private readonly List<(string Name, Func<TableSchema> Builder)> _tables = [];
    private readonly List<(string Name, Func<MaterializedViewSchema> Builder)> _materializedViews = [];
    private readonly List<(string Name, Func<DictionarySchema> Builder)> _dictionaries = [];

    public TypeMappingOptions? TypeMappings { get; set; }

    public TableBuilder<T> Table<T>(string tableName) where T : class
    {
        var builder = new TableBuilder<T>(this, tableName);
        _tables.Add((tableName, builder.Build));
        return builder;
    }

    public TableBuilder<T> Table<T>() where T : class
    {
        var name = TableBuilder<T>.ToSnakeCase(typeof(T).Name);
        return Table<T>(name);
    }

    public MaterializedViewBuilder MaterializedView(string viewName)
    {
        var builder = new MaterializedViewBuilder(this, viewName);
        _materializedViews.Add((viewName, builder.BuildSchema));
        return builder;
    }

    public DictionaryBuilder Dictionary(string dictionaryName)
    {
        var builder = new DictionaryBuilder(this, dictionaryName);
        _dictionaries.Add((dictionaryName, builder.BuildSchema));
        return builder;
    }

    public DatabaseSchema Build(string database)
    {
        var tables = _tables.Select(t => t.Builder()).ToList();
        var mvs = _materializedViews.Select(mv => mv.Builder()).ToList();
        var dicts = _dictionaries.Select(d => d.Builder()).ToList();
        return new DatabaseSchema(database, tables, mvs, dicts);
    }
}
