namespace ClickHouseSharp.Sql;

public sealed record ProjectionDef(
    string Name,
    string SelectQuery
);
