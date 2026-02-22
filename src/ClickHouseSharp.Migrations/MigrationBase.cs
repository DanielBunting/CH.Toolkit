namespace ClickHouseSharp.Migrations;

/// <summary>
/// Base class for ClickHouse schema migrations. Each migration has an Up and Down method
/// defining forward and reverse operations.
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
    /// Defines the forward migration operations.
    /// </summary>
    /// <param name="builder">The builder used to define schema operations.</param>
    public abstract void Up(MigrationBuilder builder);

    /// <summary>
    /// Defines the reverse migration operations for rollback.
    /// </summary>
    /// <param name="builder">The builder used to define schema operations.</param>
    public abstract void Down(MigrationBuilder builder);
}
