using ClickHouseSharp.Migrations;

namespace CustomMigrations.Migrations;

/// <summary>
/// Creates the events table using MergeTree engine with columns, skipping indexes, and projections.
/// </summary>
public sealed class Migration_20240101_CreateEventsTable : MigrationBase
{
    public override string Id => "20240101000000";
    public override string Name => "CreateEventsTable";

    public override void Up(MigrationBuilder builder)
    {
        builder.CreateTable("events", table =>
        {
            // Define columns with types, defaults, comments, and codecs
            table.Column("event_id", "UUID", c => c
                .Default("generateUUIDv4()")
                .SetComment("Unique identifier for each event"));

            table.Column("event_type", "LowCardinality(String)", c => c
                .SetComment("Type of event (e.g. page_view, click, purchase)")
                .SetCodec("ZSTD(1)"));

            table.Column("user_id", "UInt64");

            table.Column("session_id", "String", c => c
                .SetCodec("ZSTD(3)"));

            table.Column("properties", "Map(String, String)", c => c
                .SetComment("Arbitrary key-value properties attached to the event"));

            table.Column("revenue", "Decimal(18, 2)", c => c
                .Default("0"));

            table.Column("created_at", "DateTime", c => c
                .Default("now()"));

            table.Column("event_date", "Date", c => c
                .Default("toDate(created_at)"));

            // Engine configuration
            table.MergeTree()
                .PartitionBy("toYYYYMM(event_date)")
                .OrderBy("event_type", "user_id", "created_at")
                .PrimaryKey("(event_type, user_id)")
                .Ttl("event_date + INTERVAL 90 DAY", "DELETE")
                .Setting("index_granularity", "8192");

            // Skipping indexes for faster filtering
            table.Index("idx_session", "session_id", "bloom_filter", 4);
            table.Index("idx_revenue", "revenue", "minmax", 8);

            // Projection for fast aggregation by event type
            table.Projection("proj_event_counts",
                "SELECT event_type, event_date, count() AS cnt GROUP BY event_type, event_date");
        });
    }

    public override void Down(MigrationBuilder builder)
    {
        builder.DropTable("events");
    }
}
