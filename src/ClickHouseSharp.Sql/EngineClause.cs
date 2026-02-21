namespace ClickHouseSharp.Sql;

public sealed record EngineClause(
    string EngineName,
    IReadOnlyList<string>? EngineArgs = null,
    IReadOnlyList<string>? OrderBy = null,
    IReadOnlyList<string>? PartitionBy = null,
    string? PrimaryKey = null,
    string? SampleBy = null,
    IReadOnlyList<string>? Settings = null,
    IReadOnlyList<TtlClause>? Ttl = null
);

public sealed record TtlClause(string Expression, string? Action = null);
