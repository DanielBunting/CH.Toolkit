using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;

namespace ClickHouseSharp.Schema;

public sealed record ColumnSchema(
    string Name,
    ClickHouseType Type,
    ColumnDefault? Default = null,
    string? Comment = null,
    string? Codec = null,
    string? TtlExpression = null,
    bool IsInPrimaryKey = false,
    bool IsInSortKey = false
);
