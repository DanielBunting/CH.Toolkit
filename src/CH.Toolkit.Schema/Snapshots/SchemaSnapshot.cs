namespace CH.Toolkit.Schema.Snapshots;

/// <summary>
/// Base class for a generated, frozen snapshot of a <see cref="DatabaseSchema"/> at a point in time.
/// Each snapshot represents the state of one database immediately after a specific migration was applied.
/// </summary>
/// <remarks>
/// Snapshot files are emitted by <see cref="SnapshotCodeGenerator"/> and committed alongside migrations.
/// They allow <c>add-migration</c> to compute schema diffs entirely offline by comparing the desired
/// schema against the latest snapshot, instead of introspecting a live ClickHouse database.
/// </remarks>
public abstract class SchemaSnapshot
{
    /// <summary>
    /// The migration ID this snapshot represents the post-state of. Sortable; typically a timestamp
    /// in <c>yyyyMMddHHmmss</c> form, matching the corresponding <c>MigrationBase.Id</c>.
    /// </summary>
    public abstract string MigrationId { get; }

    /// <summary>The database name this snapshot describes.</summary>
    public abstract string DatabaseName { get; }

    /// <summary>Reconstructs the frozen <see cref="DatabaseSchema"/>.</summary>
    protected abstract DatabaseSchema Build();

    /// <summary>
    /// Returns the frozen schema. Idempotent; calls <see cref="Build"/> on every invocation, since
    /// snapshots are expected to be cheap pure constructors with no shared mutable state.
    /// </summary>
    public DatabaseSchema GetSchema() => Build();
}
