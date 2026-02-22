using ClickHouseSharp.Migrations;

namespace CustomMigrations.Migrations;

/// <summary>
/// Creates a user_profiles table using ReplacingMergeTree to keep only the latest version
/// of each user profile based on the updated_at column.
/// </summary>
public sealed class Migration_20240201_AddUserProfileTable : MigrationBase
{
    public override string Id => "20240201000000";
    public override string Name => "AddUserProfileTable";

    public override void Up(MigrationBuilder builder)
    {
        builder.CreateTable("user_profiles", table =>
        {
            table.Column("user_id", "UInt64");
            table.Column("username", "String", c => c
                .SetCodec("ZSTD(1)"));
            table.Column("email", "String", c => c
                .SetCodec("ZSTD(1)"));
            table.Column("country", "LowCardinality(String)");
            table.Column("subscription_tier", "Enum8('free' = 0, 'basic' = 1, 'premium' = 2)", c => c
                .Default("'free'"));
            table.Column("is_active", "UInt8", c => c
                .Default("1")
                .SetComment("1 = active, 0 = deactivated"));
            table.Column("signup_date", "Date");
            table.Column("updated_at", "DateTime", c => c
                .Default("now()"));

            // ReplacingMergeTree deduplicates rows by ORDER BY key, keeping the row
            // with the highest updated_at value.
            table.ReplacingMergeTree("updated_at")
                .OrderBy("user_id")
                .Setting("index_granularity", "8192");
        });
    }

    public override void Down(MigrationBuilder builder)
    {
        builder.DropTable("user_profiles");
    }
}
