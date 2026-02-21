namespace ClickHouseSharp.Schema;

public sealed record DdlOptions
{
    public string? ClusterName { get; init; }
    public bool UseIfExists { get; init; } = true;
}
