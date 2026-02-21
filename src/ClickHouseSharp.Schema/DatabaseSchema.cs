namespace ClickHouseSharp.Schema;

public sealed record DatabaseSchema(
    string Name,
    IReadOnlyList<TableSchema> Tables,
    IReadOnlyList<MaterializedViewSchema> MaterializedViews = default!,
    IReadOnlyList<DictionarySchema> Dictionaries = default!
)
{
    public IReadOnlyList<MaterializedViewSchema> MaterializedViews { get; init; } = MaterializedViews ?? [];
    public IReadOnlyList<DictionarySchema> Dictionaries { get; init; } = Dictionaries ?? [];
}
