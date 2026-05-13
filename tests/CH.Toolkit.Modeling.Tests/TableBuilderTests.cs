using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Modeling.Tests;

public class TableBuilderTests
{
    public class Event
    {
        public Guid EventId { get; set; }
        public ulong UserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public byte ShardKey { get; set; }
        public sbyte Sign { get; set; }
        public ushort Version { get; set; }
    }

    // --- PrimaryKey ---

    [Fact]
    public void PrimaryKey_SingleColumn_IsUnparenthesized()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .MergeTree()
                .OrderBy(e => e.UserId)
                .PrimaryKey(e => e.UserId)
            .Build("db");

        schema.Tables[0].Engine.PrimaryKey.Should().Be("user_id");
    }

    [Fact]
    public void PrimaryKey_MultiColumn_IsParenthesized()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .MergeTree()
                .OrderBy(e => new { e.UserId, e.CreatedAt, e.EventId })
                .PrimaryKey(e => new { e.UserId, e.CreatedAt })
            .Build("db");

        schema.Tables[0].Engine.PrimaryKey.Should().Be("(user_id, created_at)");
    }

    [Fact]
    public void PrimaryKey_DistinctFromOrderBy_IsAllowed()
    {
        // OrderBy can extend the PrimaryKey with additional columns — verify they're independent.
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .MergeTree()
                .OrderBy(e => new { e.UserId, e.CreatedAt, e.EventId })
                .PrimaryKey(e => e.UserId)
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.PrimaryKey.Should().Be("user_id");
        engine.OrderBy.Should().BeEquivalentTo(["user_id", "created_at", "event_id"]);
    }

    // --- SampleBy ---

    [Fact]
    public void SampleBy_PicksMemberName()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .MergeTree()
                .OrderBy(e => new { e.UserId, e.EventId })
                .SampleBy(e => e.ShardKey)
            .Build("db");

        schema.Tables[0].Engine.SampleBy.Should().Be("shard_key");
    }

    // --- Engine variants not exercised by SchemaBuilderTests ---

    [Fact]
    public void Engine_AggregatingMergeTree_HasNoEngineArgs()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .AggregatingMergeTree()
                .OrderBy(e => e.UserId)
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("AggregatingMergeTree");
        engine.EngineArgs.Should().BeNull();
    }

    [Fact]
    public void Engine_CollapsingMergeTree_CarriesSignColumnAsArg()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .CollapsingMergeTree(e => e.Sign)
                .OrderBy(e => e.UserId)
            .Build("db");

        schema.Tables[0].Engine.EngineArgs.Should().BeEquivalentTo(["sign"]);
    }

    [Fact]
    public void Engine_SummingMergeTree_CarriesSumColumnsAsArgs()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .SummingMergeTree(e => e.ShardKey, e => e.Version)
                .OrderBy(e => e.UserId)
            .Build("db");

        schema.Tables[0].Engine.EngineArgs.Should().BeEquivalentTo(["shard_key", "version"]);
    }

    [Fact]
    public void Engine_VersionedCollapsingMergeTree_CarriesSignAndVersion()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .VersionedCollapsingMergeTree(e => e.Sign, e => e.Version)
                .OrderBy(e => e.UserId)
            .Build("db");

        schema.Tables[0].Engine.EngineArgs.Should().BeEquivalentTo(["sign", "version"]);
    }

    // --- PartitionBy non-month ---

    [Fact]
    public void PartitionBy_FreeForm_PicksMemberName()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .MergeTree()
                .OrderBy(e => e.UserId)
                .PartitionBy(e => e.ShardKey)
            .Build("db");

        schema.Tables[0].Engine.PartitionBy.Should().BeEquivalentTo(["shard_key"]);
    }

    // --- Raw Engine string ---

    [Fact]
    public void Engine_RawString_UsesRawEngineDirectly()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .Engine("Kafka('localhost:9092', 'my_topic', 'g', 'JSONEachRow')")
                .OrderBy(e => e.UserId)
            .Build("db");

        // Raw engine bypasses the structured engine fields — EngineArgs stay null
        // and the raw string surfaces as EngineName.
        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().StartWith("Kafka(");
        engine.EngineArgs.Should().BeNull();
    }

    // --- Multiple settings & multiple TTLs ---

    [Fact]
    public void MultipleSettings_AreAllPreserved()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .MergeTree()
                .OrderBy(e => e.UserId)
                .Setting("index_granularity", "4096")
                .Setting("min_bytes_for_wide_part", "10485760")
            .Build("db");

        var settings = schema.Tables[0].Engine.Settings!;
        settings["index_granularity"].Should().Be("4096");
        settings["min_bytes_for_wide_part"].Should().Be("10485760");
    }

    [Fact]
    public void MultipleTtls_AreAllPreserved()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .MergeTree()
                .OrderBy(e => e.UserId)
                .Ttl("created_at + INTERVAL 30 DAY", "DELETE")
                .Ttl("created_at + INTERVAL 7 DAY", "TO DISK 'cold'")
            .Build("db");

        var ttls = schema.Tables[0].Engine.Ttl!;
        ttls.Should().HaveCount(2);
        ttls[0].Action.Should().Be("DELETE");
        ttls[1].Action.Should().Be("TO DISK 'cold'");
    }

    // --- Repeated configuration on same builder ---

    [Fact]
    public void OrderBy_CalledTwice_LastCallWins()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .MergeTree()
                .OrderBy(e => e.UserId)
                .OrderBy(e => e.EventId)
            .Build("db");

        schema.Tables[0].Engine.OrderBy.Should().BeEquivalentTo(["event_id"]);
    }

    [Fact]
    public void Engine_CalledTwice_LastCallWins()
    {
        var schema = new SchemaBuilder()
            .Table<Event>("events")
                .MergeTree()
                .OrderBy(e => e.UserId)
                .ReplacingMergeTree(e => e.CreatedAt)
            .Build("db");

        schema.Tables[0].Engine.EngineName.Should().Be("ReplacingMergeTree");
        schema.Tables[0].Engine.EngineArgs.Should().BeEquivalentTo(["created_at"]);
    }

    // --- Invalid expression surface ---

    [Fact]
    public void OrderBy_NonMemberAccess_Throws()
    {
        var builder = new SchemaBuilder()
            .Table<Event>("events")
                .MergeTree();

        var act = () => builder.OrderBy(e => (object)(e.UserId + 1));

        act.Should().Throw<ArgumentException>()
            .WithMessage("*property access*");
    }
}
