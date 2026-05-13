namespace CH.Toolkit.Sql;

/// <summary>
/// Render-time options that influence how <see cref="ClickHouseSqlRenderer"/> emits SQL.
/// </summary>
public sealed record ClickHouseRendererOptions
{
    /// <summary>
    /// When <c>true</c>, the renderer emits <c>IF NOT EXISTS</c> on every CREATE statement and
    /// <c>IF EXISTS</c> on every DROP statement and ALTER ADD/DROP action that supports it,
    /// regardless of node-level flags.
    /// </summary>
    /// <remarks>
    /// Used by <c>StepwiseMigrationRunner</c> to make retries safe across the rare race where a
    /// DDL succeeds but the per-step record write fails — the next attempt's re-execute then
    /// becomes a free no-op instead of throwing "already exists".
    /// </remarks>
    public bool Idempotent { get; init; } = false;
}
