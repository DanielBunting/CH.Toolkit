using ClickHouseSharp.Types;

namespace ClickHouseSharp.Sql;

public sealed record ColumnDefNode(
    string Name,
    ClickHouseType Type,
    ColumnDefault? Default = null,
    string? Comment = null,
    string? Codec = null,
    string? TtlExpression = null
) : SqlNode;

public enum ColumnDefaultKind { Default, Materialized, Alias, Ephemeral }

public sealed record ColumnDefault(ColumnDefaultKind Kind, string Expression);
