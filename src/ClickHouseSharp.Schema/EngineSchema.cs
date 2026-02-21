using ClickHouseSharp.Sql;

namespace ClickHouseSharp.Schema;

public sealed record EngineSchema(
    string EngineName,
    IReadOnlyList<string>? EngineArgs = null,
    IReadOnlyList<string> OrderBy = default!,
    IReadOnlyList<string>? PartitionBy = null,
    string? PrimaryKey = null,
    string? SampleBy = null,
    IReadOnlyList<TtlClause>? Ttl = null,
    IReadOnlyDictionary<string, string>? Settings = null
)
{
    public IReadOnlyList<string> OrderBy { get; init; } = OrderBy ?? [];
}
