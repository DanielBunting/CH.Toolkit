using ClickHouseSharp.Migrations;

namespace CustomMigrations.Migrations;

/// <summary>
/// Creates a materialized view that aggregates daily event counts by type and user,
/// along with a dictionary for fast country lookups from the user_profiles table.
/// </summary>
public sealed class Migration_20240301_CreateAggregateView : MigrationBase
{
    public override string Id => "20240301000000";
    public override string Name => "CreateAggregateView";

    public override void Up(MigrationBuilder builder)
    {
        // First, create the target table that the materialized view writes into
        builder.CreateTable("daily_event_summary", table =>
        {
            table.Column("event_date", "Date");
            table.Column("event_type", "LowCardinality(String)");
            table.Column("user_count", "AggregateFunction(uniq, UInt64)");
            table.Column("event_count", "AggregateFunction(count)");
            table.Column("total_revenue", "AggregateFunction(sum, Decimal(18, 2))");

            table.AggregatingMergeTree()
                .PartitionBy("toYYYYMM(event_date)")
                .OrderBy("event_date", "event_type");
        });

        // Create the materialized view that populates daily_event_summary
        builder.CreateMaterializedView(
            "mv_daily_event_summary",
            """
            SELECT
                event_date,
                event_type,
                uniqState(user_id) AS user_count,
                countState() AS event_count,
                sumState(revenue) AS total_revenue
            FROM events
            GROUP BY event_date, event_type
            """,
            mv =>
            {
                mv.ToTable("daily_event_summary");
            });

        // Create a dictionary for fast country lookups by user_id
        builder.CreateDictionary("user_country_dict", dict =>
        {
            dict.PrimaryKey("user_id")
                .Attribute("user_id", "UInt64")
                .Attribute("country", "String", defaultExpression: "'unknown'")
                .SourceClickHouse(db: "default", table: "user_profiles")
                .Hashed()
                .Lifetime(min: 300, max: 600)
                .Comment("Maps user_id to country for enriching event queries");
        });
    }

    public override void Down(MigrationBuilder builder)
    {
        // Drop in reverse order of creation to respect dependencies
        builder.DropDictionary("user_country_dict");
        builder.DropMaterializedView("mv_daily_event_summary");
        builder.DropTable("daily_event_summary");
    }
}
