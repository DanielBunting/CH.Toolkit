namespace ClickHouseSharp.Migrations.Runner;

public sealed record MigrationLockOptions
{
    public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan StalenessThreshold { get; init; } = TimeSpan.FromMinutes(2);
    public int MaxRetries { get; init; } = 10;
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan PostInsertDelay { get; init; } = TimeSpan.FromSeconds(2);
}
