using CH.Toolkit.Sql;
using CH.Toolkit.Types;

namespace CH.Toolkit.Schema;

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
