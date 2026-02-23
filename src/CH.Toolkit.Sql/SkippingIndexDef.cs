namespace CH.Toolkit.Sql;

public sealed record SkippingIndexDef(
    string Name,
    string Expression,
    string Type,
    int Granularity
);
