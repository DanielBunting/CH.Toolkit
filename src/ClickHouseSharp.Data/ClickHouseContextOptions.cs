using ClickHouseSharp.Query;

namespace ClickHouseSharp.Data;

/// <summary>Configuration options for <see cref="ClickHouseContext"/>.</summary>
public sealed record ClickHouseContextOptions
{
    /// <summary>ClickHouse connection string.</summary>
    public required string ConnectionString { get; init; }

    /// <summary>Target database name. Defaults to "default".</summary>
    public string Database { get; init; } = "default";

    /// <summary>Column naming convention for mapping CLR properties to ClickHouse columns.</summary>
    public ColumnNamingConvention NamingConvention { get; init; } = ColumnNamingConvention.SnakeCase;

    /// <summary>Maximum number of rows per batch during bulk insert operations.</summary>
    public int BulkInsertBatchSize { get; init; } = 100_000;
}
