using ClickHouseSharp.Schema;
using ClickHouseSharp.Types;

namespace ClickHouseSharp.Modeling;

/// <summary>
/// Fluent builder for defining a ClickHouse database schema including tables, materialized views, and dictionaries.
/// </summary>
public class SchemaBuilder
{
    private readonly List<(string Name, Func<TableSchema> Builder)> _tables = [];
    private readonly List<(string Name, Func<MaterializedViewSchema> Builder)> _materializedViews = [];
    private readonly List<(string Name, Func<DictionarySchema> Builder)> _dictionaries = [];

    /// <summary>Optional type mapping overrides for CLR-to-ClickHouse type resolution.</summary>
    public TypeMappingOptions? TypeMappings { get; set; }

    /// <summary>
    /// Defines a table with the specified name, using properties of <typeparamref name="T"/> as columns.
    /// </summary>
    /// <param name="tableName">The table name.</param>
    public TableBuilder<T> Table<T>(string tableName) where T : class
    {
        var builder = new TableBuilder<T>(this, tableName);
        _tables.Add((tableName, builder.Build));
        return builder;
    }

    /// <summary>
    /// Defines a table using the snake_case form of the type name, with properties of <typeparamref name="T"/> as columns.
    /// </summary>
    public TableBuilder<T> Table<T>() where T : class
    {
        var name = TableBuilder<T>.ToSnakeCase(typeof(T).Name);
        return Table<T>(name);
    }

    /// <summary>Defines a materialized view with the specified name.</summary>
    /// <param name="viewName">The materialized view name.</param>
    public MaterializedViewBuilder MaterializedView(string viewName)
    {
        var builder = new MaterializedViewBuilder(this, viewName);
        _materializedViews.Add((viewName, builder.BuildSchema));
        return builder;
    }

    /// <summary>Defines a dictionary with the specified name.</summary>
    /// <param name="dictionaryName">The dictionary name.</param>
    public DictionaryBuilder Dictionary(string dictionaryName)
    {
        var builder = new DictionaryBuilder(this, dictionaryName);
        _dictionaries.Add((dictionaryName, builder.BuildSchema));
        return builder;
    }

    /// <summary>
    /// Builds the complete <see cref="DatabaseSchema"/> for the specified database.
    /// </summary>
    /// <param name="database">The database name.</param>
    /// <returns>The constructed database schema.</returns>
    public DatabaseSchema Build(string database)
    {
        var tables = _tables.Select(t => t.Builder()).ToList();
        var mvs = _materializedViews.Select(mv => mv.Builder()).ToList();
        var dicts = _dictionaries.Select(d => d.Builder()).ToList();
        return new DatabaseSchema(database, tables, mvs, dicts);
    }
}
