namespace ClickHouseSharp.Schema;

public sealed record MaterializedViewSchema(
    string Name,
    string SelectQuery,
    string? TargetTable = null,
    EngineSchema? Engine = null,
    IReadOnlyList<ColumnSchema>? Columns = null,
    string? Comment = null,
    bool Populate = false,
    string? OnCluster = null
)
{
    public bool Equals(MaterializedViewSchema? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;

        return Name == other.Name &&
               SelectQuery == other.SelectQuery &&
               TargetTable == other.TargetTable &&
               Engine == other.Engine &&
               Comment == other.Comment &&
               Populate == other.Populate &&
               OnCluster == other.OnCluster &&
               ColumnsEqual(Columns, other.Columns);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Name);
        hash.Add(SelectQuery);
        hash.Add(TargetTable);
        hash.Add(Engine);
        hash.Add(Comment);
        hash.Add(Populate);
        hash.Add(OnCluster);
        if (Columns is not null)
        {
            foreach (var col in Columns)
                hash.Add(col);
        }
        return hash.ToHashCode();
    }

    private static bool ColumnsEqual(IReadOnlyList<ColumnSchema>? a, IReadOnlyList<ColumnSchema>? b)
    {
        if (a is null && b is null) return true;
        if (a is null || b is null) return false;
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }
}
