namespace ClickHouseSharp.Migrations.Runner;

public enum StepStatus { Applied, Skipped, Failed }

public sealed record StepResult(
    string MigrationId,
    string MigrationName,
    StepStatus Status,
    string? Error = null
);

public sealed record MigrationResult(
    IReadOnlyList<string> Applied,
    IReadOnlyList<string> Skipped,
    bool Success,
    string? Error = null
)
{
    public IReadOnlyList<StepResult> Steps { get; init; } = [];
    public StepResult? FailedStep { get; init; }
}

public sealed record MigrationInfo(string Id, string Name, string Checksum);

public sealed record ChecksumMismatch(string Id, string Expected, string Actual);
