using ClickHouseSharp.Migrations;

namespace CustomMigrations.Migrations;

/// <summary>
/// Alters the events table: adds a new column, a new skipping index, and executes
/// a raw SQL step to optimize the table after structural changes.
/// </summary>
public sealed class Migration_20240401_AlterEventsTable : MigrationBase
{
    public override string Id => "20240401000000";
    public override string Name => "AlterEventsTable";

    public override void Up(MigrationBuilder builder)
    {
        // Add a column for tracking the referring URL
        builder.AddColumn("events", "referrer_url", "Nullable(String)", c => c
            .SetComment("HTTP referrer URL, if available")
            .SetCodec("ZSTD(3)"));

        // Add a column for the device category
        builder.AddColumn("events", "device_type", "LowCardinality(String)", c => c
            .Default("'unknown'")
            .SetComment("Device category: desktop, mobile, tablet, unknown"));

        // Add a skipping index on the new referrer column
        builder.AddIndex("events", "idx_referrer", "referrer_url", "bloom_filter(0.01)", 2);

        // Raw SQL step: materialize the projection added in the first migration
        // so that existing data is indexed, not just new inserts.
        builder.Sql("ALTER TABLE events MATERIALIZE PROJECTION proj_event_counts");

        // Raw SQL step: optimize the table to merge parts after schema changes
        builder.Sql("OPTIMIZE TABLE events FINAL");
    }

    public override void Down(MigrationBuilder builder)
    {
        // Drop in reverse order
        builder.DropIndex("events", "idx_referrer");
        builder.DropColumn("events", "device_type");
        builder.DropColumn("events", "referrer_url");
    }
}
