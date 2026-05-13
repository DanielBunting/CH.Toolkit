namespace CH.Toolkit.Migrations;

/// <summary>
/// Base class for ClickHouse schema migrations. CH.Toolkit is forward-only — there is no
/// Down/rollback method. The runner applies each migration's <see cref="Migrate"/> body once
/// and records it in <c>_chsharp_migrations</c>; to undo a change, author a new migration.
/// </summary>
public abstract class MigrationBase
{
    /// <summary>
    /// Unique identifier for this migration, typically a timestamp (e.g. "20240101120000").
    /// </summary>
    public abstract string Id { get; }

    /// <summary>
    /// Human-readable name for this migration.
    /// </summary>
    public abstract string Name { get; }

    /// <summary>
    /// Defines the schema operations this migration applies. Called once by the runner during
    /// <c>MigrateAsync</c>; subsequent runs skip the migration based on <see cref="Id"/>.
    /// </summary>
    /// <param name="builder">The builder used to define schema operations.</param>
    public abstract void Migrate(MigrationBuilder builder);
}
