using CH.Toolkit.Modeling;

namespace SnapshotMigrations;

/// <summary>
/// Declarative schema definition for the analytics database, EF-Core-DbContext style.
/// Inherits <see cref="SchemaContext"/> and overrides <see cref="OnModelCreating"/> to declare
/// every table in one canonical place — no long fluent chains buried in Program.cs.
/// </summary>
/// <remarks>
/// The class name <c>AnalyticsSchema</c> is automatically converted to the database name
/// <c>analytics</c> by stripping the trailing "Schema" and snake-casing the rest. Override
/// <see cref="DatabaseName"/> to set it explicitly.
/// </remarks>
public sealed class AnalyticsSchema : SchemaContext
{
    protected override void OnModelCreating(SchemaBuilder builder)
    {
        // Events table — captures every analytics event with month-level partitioning.
        // Country is LowCardinality<String> for fast filtering, and we add a bloom_filter
        // skipping index on it for fast country-based lookups.
        builder.Table<Event>("events")
            .MergeTree()
            .OrderBy(e => new { e.Timestamp, e.EventId })
            .PartitionByMonth(e => e.Timestamp)
            .Column(e => e.Country).LowCardinalityString().Table
            .Column(e => e.Revenue).Decimal(18, 4).Table
            .Index("idx_country", "country", "bloom_filter(0.01)", 4)
            .Comment("Web analytics events with country-indexed search");

        // User profiles table — ReplacingMergeTree deduplicates by UserId, keeping the row
        // with the latest UpdatedAt. New table relative to the previous snapshot.
        builder.Table<UserProfile>("user_profiles")
            .ReplacingMergeTree(u => u.UpdatedAt)
            .OrderBy(u => u.UserId);
    }
}
