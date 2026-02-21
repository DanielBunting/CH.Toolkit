using ClickHouseSharp.Schema;
using FluentAssertions;

namespace ClickHouseSharp.Migrations.Tests;

public class MigrationTableBuilderTests
{
    private static TableSchema BuildTable(Action<MigrationTableBuilder> configure)
    {
        var builder = new MigrationTableBuilder("test_table");
        builder.Column("id", "UInt64");
        configure(builder);
        return builder.Build();
    }

    [Fact]
    public void CollapsingMergeTree()
    {
        var table = BuildTable(t => t.CollapsingMergeTree("sign").OrderBy("id"));
        table.Engine.EngineName.Should().Be("CollapsingMergeTree");
        table.Engine.EngineArgs.Should().BeEquivalentTo(["sign"]);
    }

    [Fact]
    public void VersionedCollapsingMergeTree()
    {
        var table = BuildTable(t => t.VersionedCollapsingMergeTree("sign", "ver").OrderBy("id"));
        table.Engine.EngineName.Should().Be("VersionedCollapsingMergeTree");
        table.Engine.EngineArgs.Should().BeEquivalentTo(["sign", "ver"]);
    }

    [Fact]
    public void GraphiteMergeTree()
    {
        var table = BuildTable(t => t.GraphiteMergeTree("graphite_rollup").OrderBy("id"));
        table.Engine.EngineName.Should().Be("GraphiteMergeTree");
        table.Engine.EngineArgs.Should().BeEquivalentTo(["graphite_rollup"]);
    }

    [Fact]
    public void Log()
    {
        var table = BuildTable(t => t.Log());
        table.Engine.EngineName.Should().Be("Log");
        table.Engine.EngineArgs.Should().BeNull();
    }

    [Fact]
    public void StripeLog()
    {
        var table = BuildTable(t => t.StripeLog());
        table.Engine.EngineName.Should().Be("StripeLog");
    }

    [Fact]
    public void TinyLog()
    {
        var table = BuildTable(t => t.TinyLog());
        table.Engine.EngineName.Should().Be("TinyLog");
    }

    [Fact]
    public void Memory()
    {
        var table = BuildTable(t => t.Memory());
        table.Engine.EngineName.Should().Be("Memory");
    }

    [Fact]
    public void Null()
    {
        var table = BuildTable(t => t.Null());
        table.Engine.EngineName.Should().Be("Null");
    }

    [Fact]
    public void SetEngine()
    {
        var table = BuildTable(t => t.SetEngine().OrderBy("id"));
        table.Engine.EngineName.Should().Be("Set");
    }

    [Fact]
    public void Buffer()
    {
        var table = BuildTable(t => t.Buffer("default", "dest", 16, 10, 100, 10000, 1000000, 10000000, 100000000));
        table.Engine.EngineName.Should().Be("Buffer");
        table.Engine.EngineArgs.Should().HaveCount(9);
    }

    [Fact]
    public void Distributed()
    {
        var table = BuildTable(t => t.Distributed("cluster1", "default", "events", "rand()"));
        table.Engine.EngineName.Should().Be("Distributed");
        table.Engine.EngineArgs.Should().BeEquivalentTo(["cluster1", "default", "events", "rand()"]);
    }

    [Fact]
    public void Merge()
    {
        var table = BuildTable(t => t.Merge("default", "^events_"));
        table.Engine.EngineName.Should().Be("Merge");
        table.Engine.EngineArgs.Should().BeEquivalentTo(["default", "^events_"]);
    }

    [Fact]
    public void File()
    {
        var table = BuildTable(t => t.File("CSV"));
        table.Engine.EngineName.Should().Be("File");
        table.Engine.EngineArgs.Should().BeEquivalentTo(["CSV"]);
    }

    [Fact]
    public void Url()
    {
        var table = BuildTable(t => t.Url("http://example.com", "CSV"));
        table.Engine.EngineName.Should().Be("URL");
    }

    [Fact]
    public void KeeperMap()
    {
        var table = BuildTable(t => t.KeeperMap("/keeper/table"));
        table.Engine.EngineName.Should().Be("KeeperMap");
        table.Engine.EngineArgs.Should().BeEquivalentTo(["/keeper/table"]);
    }

    [Fact]
    public void EmbeddedRocksDB()
    {
        var table = BuildTable(t => t.EmbeddedRocksDB());
        table.Engine.EngineName.Should().Be("EmbeddedRocksDB");
        table.Engine.EngineArgs.Should().BeNull();
    }

    [Fact]
    public void StructuredEngine()
    {
        var table = BuildTable(t => t.Engine("Kafka", "localhost:9092", "topic1").Setting("kafka_broker_list", "localhost:9092"));
        table.Engine.EngineName.Should().Be("Kafka");
        table.Engine.EngineArgs.Should().BeEquivalentTo(["localhost:9092", "topic1"]);
        table.Engine.Settings!["kafka_broker_list"].Should().Be("localhost:9092");
    }

    [Fact]
    public void Replicated_MergeTree()
    {
        var table = BuildTable(t => t.ReplicatedMergeTree().OrderBy("id"));
        table.Engine.EngineName.Should().Be("ReplicatedMergeTree");
        table.Engine.EngineArgs.Should().HaveCount(2);
        table.Engine.EngineArgs![0].Should().Be("/clickhouse/tables/{shard}/{database}/{table}");
        table.Engine.EngineArgs[1].Should().Be("{replica}");
    }

    [Fact]
    public void Replicated_WithCustomPaths()
    {
        var table = BuildTable(t => t.ReplicatedMergeTree("/custom", "r1").OrderBy("id"));
        table.Engine.EngineArgs![0].Should().Be("/custom");
        table.Engine.EngineArgs[1].Should().Be("r1");
    }

    [Fact]
    public void Replicated_ReplacingMergeTree_PreservesArgs()
    {
        var table = BuildTable(t => t.ReplicatedReplacingMergeTree(args: ["ver"]).OrderBy("id"));
        table.Engine.EngineName.Should().Be("ReplicatedReplacingMergeTree");
        table.Engine.EngineArgs.Should().HaveCount(3);
        table.Engine.EngineArgs![2].Should().Be("ver");
    }

    [Fact]
    public void Replicated_MergeTree_WithCluster()
    {
        var table = BuildTable(t => t.ReplicatedMergeTree(cluster: "prod").OrderBy("id"));
        table.OnCluster.Should().Be("prod");
    }
}
