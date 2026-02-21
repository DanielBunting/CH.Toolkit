namespace ClickHouseSharp.Schema;

public static class EngineNames
{
    public static readonly HashSet<string> MergeTreeFamily =
    [
        "MergeTree", "ReplacingMergeTree", "SummingMergeTree", "AggregatingMergeTree",
        "CollapsingMergeTree", "VersionedCollapsingMergeTree", "GraphiteMergeTree"
    ];

    public static bool IsMergeTreeFamily(string engineName) =>
        MergeTreeFamily.Contains(engineName);

    public static bool IsReplicatedMergeTree(string engineName) =>
        engineName.StartsWith("Replicated") && MergeTreeFamily.Contains(engineName["Replicated".Length..]);

    public static string GetBaseMergeTreeEngine(string replicatedEngineName) =>
        replicatedEngineName["Replicated".Length..];
}
