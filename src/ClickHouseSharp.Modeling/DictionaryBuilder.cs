using ClickHouseSharp.Schema;
using ClickHouseSharp.Types;

namespace ClickHouseSharp.Modeling;

public class DictionaryBuilder
{
    private readonly SchemaBuilder _schemaBuilder;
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

    internal DictionaryBuilder(SchemaBuilder schemaBuilder, string name)
    {
        _schemaBuilder = schemaBuilder;
        _name = name;
    }

    public DictionaryBuilder PrimaryKey(string keyColumn)
    { _primaryKeys.Add(keyColumn); return this; }

    public DictionaryBuilder Attribute(string name, string type, string? defaultExpression = null,
        bool isInjective = false, bool isHierarchical = false)
    {
        _attributes.Add(new DictionaryAttribute(
            name, ClickHouseTypeParser.Parse(type), defaultExpression, isInjective, isHierarchical));
        return this;
    }

    public DictionaryBuilder Source(string type, Dictionary<string, string> settings)
    { _sourceType = type; _sourceSettings = settings; return this; }

    public DictionaryBuilder SourceClickHouse(string db, string table,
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

    public DictionaryBuilder Layout(string type, Dictionary<string, string>? parameters = null)
    { _layoutType = type; _layoutParameters = parameters; return this; }

    public DictionaryBuilder Flat()
    { _layoutType = "FLAT"; _layoutParameters = null; return this; }

    public DictionaryBuilder Hashed()
    { _layoutType = "HASHED"; _layoutParameters = null; return this; }

    public DictionaryBuilder Cache(int sizeInCells = 10000)
    {
        _layoutType = "CACHE";
        _layoutParameters = new Dictionary<string, string> { ["SIZE_IN_CELLS"] = sizeInCells.ToString() };
        return this;
    }

    public DictionaryBuilder ComplexKeyHashed()
    { _layoutType = "COMPLEX_KEY_HASHED"; _layoutParameters = null; return this; }

    public DictionaryBuilder Lifetime(int min, int max)
    { _lifetimeMin = min; _lifetimeMax = max; return this; }

    public DictionaryBuilder Comment(string comment)
    { _comment = comment; return this; }

    public DatabaseSchema Build(string database) => _schemaBuilder.Build(database);

    public DictionaryBuilder Dictionary(string dictionaryName) =>
        _schemaBuilder.Dictionary(dictionaryName);

    public MaterializedViewBuilder MaterializedView(string viewName) =>
        _schemaBuilder.MaterializedView(viewName);

    internal DictionarySchema BuildSchema()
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
