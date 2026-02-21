using ClickHouseSharp.Sql;

namespace ClickHouseSharp.Schema;

public sealed record TableSchema(
    string Name,
    IReadOnlyList<ColumnSchema> Columns,
    EngineSchema Engine,
    IReadOnlyList<SkippingIndexDef> Indexes = default!,
    IReadOnlyList<ProjectionDef> Projections = default!,
    string? Comment = null,
    string? OnCluster = null
)
{
    public IReadOnlyList<SkippingIndexDef> Indexes { get; init; } = Indexes ?? [];
    public IReadOnlyList<ProjectionDef> Projections { get; init; } = Projections ?? [];
}
