using CH.Toolkit.Modeling;
using CH.Toolkit.Schema;
using FluentAssertions;

namespace CH.Toolkit.Modeling.Tests;

public class SchemaContextTests
{
    private sealed class AnalyticsSchema : SchemaContext
    {
        protected override void OnModelCreating(SchemaBuilder builder)
        {
            builder.Table<Event>("events")
                .MergeTree()
                .OrderBy(e => e.Timestamp);

            builder.Table<UserProfile>("user_profiles")
                .ReplacingMergeTree(u => u.UpdatedAt)
                .OrderBy(u => u.UserId);
        }
    }

    private sealed class CustomNamedContext : SchemaContext
    {
        public override string DatabaseName => "explicit_name";
        protected override void OnModelCreating(SchemaBuilder builder) =>
            builder.Table<Event>("events").MergeTree().OrderBy(e => e.Timestamp);
    }

    private sealed class WebOrderTrackingSchemaContext : SchemaContext
    {
        protected override void OnModelCreating(SchemaBuilder builder) =>
            builder.Table<Event>("events").MergeTree().OrderBy(e => e.Timestamp);
    }

    [Fact]
    public void BuildSchema_DerivesSnakeCaseDatabaseNameFromTypeNameStrippingSchemaSuffix()
    {
        var ctx = new AnalyticsSchema();

        ctx.DatabaseName.Should().Be("analytics");
        ctx.BuildSchema().Name.Should().Be("analytics");
    }

    [Fact]
    public void BuildSchema_DerivesSnakeCaseFromMultiWordTypeName()
    {
        var ctx = new WebOrderTrackingSchemaContext();

        ctx.DatabaseName.Should().Be("web_order_tracking");
    }

    [Fact]
    public void BuildSchema_RespectsExplicitDatabaseNameOverride()
    {
        var ctx = new CustomNamedContext();

        ctx.DatabaseName.Should().Be("explicit_name");
        ctx.BuildSchema().Name.Should().Be("explicit_name");
    }

    [Fact]
    public void BuildSchema_ResolvesAllDeclaredTables()
    {
        var ctx = new AnalyticsSchema();

        var schema = ctx.BuildSchema();

        schema.Tables.Should().HaveCount(2);
        schema.Tables.Select(t => t.Name).Should().BeEquivalentTo("events", "user_profiles");
    }

    [Fact]
    public void BuildSchema_IsIdempotent()
    {
        var ctx = new AnalyticsSchema();

        var first = ctx.BuildSchema();
        var second = ctx.BuildSchema();

        first.Should().BeEquivalentTo(second);
    }

    // ──────────────────────── Phase 6 gap-fill: name-derivation edge cases ────────────────────────

    private sealed class Schema : SchemaContext
    {
        protected override void OnModelCreating(SchemaBuilder builder) =>
            builder.Table<Event>("events").MergeTree().OrderBy(e => e.Timestamp);
    }

    private sealed class Analytics : SchemaContext
    {
        protected override void OnModelCreating(SchemaBuilder builder) =>
            builder.Table<Event>("events").MergeTree().OrderBy(e => e.Timestamp);
    }

    private sealed class HTTPLogsSchema : SchemaContext
    {
        protected override void OnModelCreating(SchemaBuilder builder) =>
            builder.Table<Event>("events").MergeTree().OrderBy(e => e.Timestamp);
    }

    [Fact]
    public void DeriveDatabaseName_TypeNameIsOnlyTheSuffix_FallsBackToFullName()
    {
        // The implementation falls back to the original type name (lowercased per snake_case
        // rule) when stripping the "Schema" suffix would leave an empty string.
        new Schema().DatabaseName.Should().Be("schema");
    }

    [Fact]
    public void DeriveDatabaseName_SingleWordNoSuffix_LowercaseAsIs()
    {
        new Analytics().DatabaseName.Should().Be("analytics");
    }

    [Fact]
    public void DeriveDatabaseName_AcronymPrefix_RemainsDeterministic()
    {
        // The current snake-case rule inserts an underscore at every transition where the
        // previous char is lower OR the next char is lower. For "HTTPLogs", the boundary
        // between the 'P' and 'L' (where 'L' is followed by lower 'o') is the only insertion
        // point. We assert the actual observed output (not a guess) so a future tweak to the
        // algorithm is caught by this test.
        new HTTPLogsSchema().DatabaseName.Should().Be("http_logs");
    }

    public sealed class Event
    {
        public Guid EventId { get; set; }
        public DateTime Timestamp { get; set; }
        public string EventName { get; set; } = "";
    }

    public sealed class UserProfile
    {
        public ulong UserId { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
