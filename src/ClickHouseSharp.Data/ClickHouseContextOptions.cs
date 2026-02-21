using ClickHouseSharp.Query;

namespace ClickHouseSharp.Data;

public sealed record ClickHouseContextOptions
{
    public required string ConnectionString { get; init; }
    public string Database { get; init; } = "default";
    public ColumnNamingConvention NamingConvention { get; init; } = ColumnNamingConvention.SnakeCase;
    public int BulkInsertBatchSize { get; init; } = 100_000;
}
