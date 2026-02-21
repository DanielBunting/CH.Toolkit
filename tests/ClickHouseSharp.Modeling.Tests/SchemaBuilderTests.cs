using ClickHouseSharp.Modeling;
using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;
using FluentAssertions;

namespace ClickHouseSharp.Modeling.Tests;

public class SchemaBuilderTests
{
    // Test POCOs
    public class UserEvent
    {
        public Guid EventId { get; set; }
        public ulong UserId { get; set; }
        public string EventType { get; set; } = "";
        public string Payload { get; set; } = "";
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class SimpleEntity
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
    }

    public class AllTypes
    {
        public bool Flag { get; set; }
        public byte Small { get; set; }
        public int Number { get; set; }
        public long BigNumber { get; set; }
        public float Rate { get; set; }
        public double Precise { get; set; }
        public decimal Amount { get; set; }
        public string Text { get; set; } = "";
        public DateTime Timestamp { get; set; }
        public DateOnly Day { get; set; }
        public Guid UniqueId { get; set; }
    }

    public enum Status { Active = 1, Inactive = 2, Deleted = 3 }

    public class WithEnum
    {
        public int Id { get; set; }
        public string StatusName { get; set; } = "";
    }

    [Fact]
    public void AutoDiscovery_MapsAllProperties()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("simple")
                .MergeTree()
                .OrderBy(e => e.Id)
            .Build("db");

        schema.Tables.Should().HaveCount(1);
        var table = schema.Tables[0];
        table.Columns.Should().HaveCount(2);
        table.Columns[0].Name.Should().Be("id");
        table.Columns[0].Type.Should().Be(new ChInt32());
        table.Columns[1].Name.Should().Be("name");
        table.Columns[1].Type.Should().Be(new ChString());
    }

    [Fact]
    public void SnakeCase_PropertyNames()
    {
        var schema = new SchemaBuilder()
            .Table<UserEvent>("user_events")
                .MergeTree()
                .OrderBy(e => e.UserId)
            .Build("db");

        var table = schema.Tables[0];
        table.Columns.Select(c => c.Name).Should().BeEquivalentTo(
            ["event_id", "user_id", "event_type", "payload", "created_at"]);
    }

    [Fact]
    public void DefaultTypeMappings()
    {
        var schema = new SchemaBuilder()
            .Table<AllTypes>("all_types")
                .MergeTree()
                .OrderBy(e => e.Number)
            .Build("db");

        var cols = schema.Tables[0].Columns.ToDictionary(c => c.Name);
        cols["flag"].Type.Should().Be(new ChBool());
        cols["small"].Type.Should().Be(new ChUInt8());
        cols["number"].Type.Should().Be(new ChInt32());
        cols["big_number"].Type.Should().Be(new ChInt64());
        cols["rate"].Type.Should().Be(new ChFloat32());
        cols["precise"].Type.Should().Be(new ChFloat64());
        cols["amount"].Type.Should().Be(new ChDecimal(18, 4));
        cols["text"].Type.Should().Be(new ChString());
        cols["timestamp"].Type.Should().Be(new ChDateTime());
        cols["day"].Type.Should().Be(new ChDate());
        cols["unique_id"].Type.Should().Be(new ChUuid());
    }

    [Fact]
    public void FluentOverride_LowCardinalityString()
    {
        var schema = new SchemaBuilder()
            .Table<UserEvent>("events")
                .MergeTree()
                .OrderBy(e => e.UserId)
                .Column(e => e.EventType).LowCardinalityString().Table
            .Build("db");

        var col = schema.Tables[0].Columns.First(c => c.Name == "event_type");
        col.Type.Should().Be(new ChLowCardinality(new ChString()));
    }

    [Fact]
    public void FluentOverride_DateTime64()
    {
        var schema = new SchemaBuilder()
            .Table<UserEvent>("events")
                .MergeTree()
                .OrderBy(e => e.UserId)
                .Column(e => e.CreatedAt).DateTime64(3, "UTC").Table
            .Build("db");

        var col = schema.Tables[0].Columns.First(c => c.Name == "created_at");
        col.Type.Should().Be(new ChDateTime64(3, "UTC"));
    }

    [Fact]
    public void FluentOverride_Nullable()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .MergeTree()
                .OrderBy(e => e.Id)
                .Column(e => e.Name).Nullable().Table
            .Build("db");

        var col = schema.Tables[0].Columns.First(c => c.Name == "name");
        col.Type.Should().Be(new ChNullable(new ChString()));
    }

    [Fact]
    public void FluentOverride_DefaultExpression()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .MergeTree()
                .OrderBy(e => e.Id)
                .Column(e => e.Name).Default("'unknown'").Table
            .Build("db");

        var col = schema.Tables[0].Columns.First(c => c.Name == "name");
        col.Default.Should().Be(new ColumnDefault(ColumnDefaultKind.Default, "'unknown'"));
    }

    [Fact]
    public void FluentOverride_MaterializedExpression()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .MergeTree()
                .OrderBy(e => e.Id)
                .Column(e => e.Name).Materialized("toString(id)").Table
            .Build("db");

        var col = schema.Tables[0].Columns.First(c => c.Name == "name");
        col.Default!.Kind.Should().Be(ColumnDefaultKind.Materialized);
    }

    [Fact]
    public void FluentOverride_Codec()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .MergeTree()
                .OrderBy(e => e.Id)
                .Column(e => e.Name).Codec("ZSTD(3)").Table
            .Build("db");

        var col = schema.Tables[0].Columns.First(c => c.Name == "name");
        col.Codec.Should().Be("ZSTD(3)");
    }

    [Fact]
    public void FluentOverride_Comment()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .MergeTree()
                .OrderBy(e => e.Id)
                .Column(e => e.Name).Comment("User name").Table
            .Build("db");

        var col = schema.Tables[0].Columns.First(c => c.Name == "name");
        col.Comment.Should().Be("User name");
    }

    [Fact]
    public void FluentOverride_Enum8()
    {
        var schema = new SchemaBuilder()
            .Table<WithEnum>("t")
                .MergeTree()
                .OrderBy(e => e.Id)
                .Column(e => e.StatusName).Enum8<Status>().Table
            .Build("db");

        var col = schema.Tables[0].Columns.First(c => c.Name == "status_name");
        col.Type.Should().BeOfType<ChEnum8>();
        var enum8 = (ChEnum8)col.Type;
        enum8.Members.Should().Contain(("Active", (sbyte)1));
        enum8.Members.Should().Contain(("Inactive", (sbyte)2));
        enum8.Members.Should().Contain(("Deleted", (sbyte)3));
    }

    [Fact]
    public void Engine_ReplacingMergeTree()
    {
        var schema = new SchemaBuilder()
            .Table<UserEvent>("events")
                .ReplacingMergeTree(e => e.CreatedAt)
                .OrderBy(e => new { e.UserId, e.EventId })
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("ReplacingMergeTree");
        engine.EngineArgs.Should().BeEquivalentTo(["created_at"]);
    }

    [Fact]
    public void Engine_MergeTree_WithPartitioning()
    {
        var schema = new SchemaBuilder()
            .Table<UserEvent>("events")
                .MergeTree()
                .OrderBy(e => new { e.UserId, e.CreatedAt, e.EventId })
                .PartitionByMonth(e => e.CreatedAt)
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.OrderBy.Should().BeEquivalentTo(["user_id", "created_at", "event_id"]);
        engine.PartitionBy.Should().BeEquivalentTo(["toYYYYMM(created_at)"]);
    }

    [Fact]
    public void TableLevel_Index()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .MergeTree()
                .OrderBy(e => e.Id)
                .Index("idx_name", "name", "set(100)", 4)
            .Build("db");

        schema.Tables[0].Indexes.Should().HaveCount(1);
        schema.Tables[0].Indexes[0].Name.Should().Be("idx_name");
    }

    [Fact]
    public void TableLevel_Projection()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .MergeTree()
                .OrderBy(e => e.Id)
                .Projection("proj", "SELECT name, count() GROUP BY name")
            .Build("db");

        schema.Tables[0].Projections.Should().HaveCount(1);
    }

    [Fact]
    public void TableLevel_Settings()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .MergeTree()
                .OrderBy(e => e.Id)
                .Setting("index_granularity", "4096")
            .Build("db");

        schema.Tables[0].Engine.Settings!["index_granularity"].Should().Be("4096");
    }

    [Fact]
    public void TableLevel_Ttl()
    {
        var schema = new SchemaBuilder()
            .Table<UserEvent>("events")
                .MergeTree()
                .OrderBy(e => e.UserId)
                .Ttl("created_at + INTERVAL 30 DAY", "DELETE")
            .Build("db");

        schema.Tables[0].Engine.Ttl.Should().HaveCount(1);
        schema.Tables[0].Engine.Ttl![0].Expression.Should().Be("created_at + INTERVAL 30 DAY");
    }

    [Fact]
    public void TableLevel_Comment()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .MergeTree()
                .OrderBy(e => e.Id)
                .Comment("My table")
            .Build("db");

        schema.Tables[0].Comment.Should().Be("My table");
    }

    [Fact]
    public void MultipleTables()
    {
        var builder = new SchemaBuilder();
        builder.Table<SimpleEntity>("entities").MergeTree().OrderBy(e => e.Id);
        builder.Table<UserEvent>("events").MergeTree().OrderBy(e => e.UserId);
        var schema = builder.Build("db");

        schema.Tables.Should().HaveCount(2);
        schema.Tables[0].Name.Should().Be("entities");
        schema.Tables[1].Name.Should().Be("events");
    }

    [Fact]
    public void AutoTableName_FromClassName()
    {
        var builder = new SchemaBuilder();
        builder.Table<SimpleEntity>().MergeTree().OrderBy(e => e.Id);
        var schema = builder.Build("db");

        schema.Tables[0].Name.Should().Be("simple_entity");
    }

    [Fact]
    public void RoundTrip_SchemaBuilder_ToDdl()
    {
        var schema = new SchemaBuilder()
            .Table<UserEvent>("user_events")
                .MergeTree()
                .OrderBy(e => new { e.UserId, e.CreatedAt, e.EventId })
                .PartitionByMonth(e => e.CreatedAt)
                .Column(e => e.EventType).LowCardinalityString().Table
                .Column(e => e.CreatedAt).DateTime64(3).Table
            .Build("analytics");

        var compiler = new DdlCompiler();
        var renderer = new ClickHouseSqlRenderer();
        var nodes = compiler.CompileCreateDatabase(schema);
        var sql = renderer.Render(nodes);

        sql.Should().Contain("CREATE TABLE");
        sql.Should().Contain("user_events");
        sql.Should().Contain("LowCardinality(String)");
        sql.Should().Contain("DateTime64(3)");
        sql.Should().Contain("ORDER BY (user_id, created_at, event_id)");
        sql.Should().Contain("PARTITION BY (toYYYYMM(created_at))");
    }

    // --- Materialized View tests ---

    [Fact]
    public void MaterializedView_ToTable_BuildsCorrectSchema()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("simple")
                .MergeTree()
                .OrderBy(e => e.Id)
            .MaterializedView("mv_simple")
                .ToTable("simple_agg")
                .SelectQuery("SELECT count() AS cnt FROM simple")
            .Build("db");

        schema.MaterializedViews.Should().HaveCount(1);
        var mv = schema.MaterializedViews[0];
        mv.Name.Should().Be("mv_simple");
        mv.TargetTable.Should().Be("simple_agg");
        mv.SelectQuery.Should().Be("SELECT count() AS cnt FROM simple");
        mv.Engine.Should().BeNull();
    }

    [Fact]
    public void MaterializedView_WithEngine_BuildsCorrectSchema()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("simple")
                .MergeTree()
                .OrderBy(e => e.Id)
            .MaterializedView("mv_simple")
                .SummingMergeTree()
                .OrderBy("name")
                .SelectQuery("SELECT name, count() AS cnt FROM simple GROUP BY name")
            .Build("db");

        schema.MaterializedViews.Should().HaveCount(1);
        var mv = schema.MaterializedViews[0];
        mv.Engine.Should().NotBeNull();
        mv.Engine!.EngineName.Should().Be("SummingMergeTree");
        mv.Engine.OrderBy.Should().BeEquivalentTo(["name"]);
    }

    [Fact]
    public void MaterializedView_WithTable_BuildsBoth()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("simple")
                .MergeTree()
                .OrderBy(e => e.Id)
            .MaterializedView("mv_simple")
                .ToTable("simple_agg")
                .SelectQuery("SELECT 1")
            .Build("db");

        schema.Tables.Should().HaveCount(1);
        schema.MaterializedViews.Should().HaveCount(1);
    }

    [Fact]
    public void Build_MultipleMaterializedViews()
    {
        var builder = new SchemaBuilder();
        builder.Table<SimpleEntity>("t").MergeTree().OrderBy(e => e.Id);
        builder.MaterializedView("mv1").ToTable("t1").SelectQuery("SELECT 1");
        builder.MaterializedView("mv2").SummingMergeTree().OrderBy("id").SelectQuery("SELECT 2");
        var schema = builder.Build("db");

        schema.MaterializedViews.Should().HaveCount(2);
        schema.MaterializedViews[0].Name.Should().Be("mv1");
        schema.MaterializedViews[1].Name.Should().Be("mv2");
    }

    [Fact]
    public void MaterializedView_ChainedFromTableBuilder()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("simple")
                .MergeTree()
                .OrderBy(e => e.Id)
                .MaterializedView("mv_from_table")
                    .ToTable("agg")
                    .SelectQuery("SELECT 1")
            .Build("db");

        schema.Tables.Should().HaveCount(1);
        schema.MaterializedViews.Should().HaveCount(1);
        schema.MaterializedViews[0].Name.Should().Be("mv_from_table");
    }

    // --- Dictionary tests ---

    [Fact]
    public void Dictionary_Basic_BuildsCorrectSchema()
    {
        var schema = new SchemaBuilder()
            .Dictionary("country_codes")
                .PrimaryKey("id")
                .Attribute("name", "String")
                .SourceClickHouse("db", "countries")
                .Flat()
                .Lifetime(0, 300)
            .Build("db");

        schema.Dictionaries.Should().HaveCount(1);
        var dict = schema.Dictionaries[0];
        dict.Name.Should().Be("country_codes");
        dict.PrimaryKeys.Should().BeEquivalentTo(["id"]);
        dict.Attributes.Should().HaveCount(1);
        dict.Attributes[0].Name.Should().Be("name");
        dict.Layout.Type.Should().Be("FLAT");
        dict.Lifetime.Min.Should().Be(0);
        dict.Lifetime.Max.Should().Be(300);
    }

    [Fact]
    public void Dictionary_WithMultipleAttributes()
    {
        var schema = new SchemaBuilder()
            .Dictionary("products")
                .PrimaryKey("product_id")
                .Attribute("name", "String")
                .Attribute("price", "Float64", defaultExpression: "0.0")
                .Attribute("category", "String", isInjective: true)
                .SourceClickHouse("db", "product_source")
                .Hashed()
                .Lifetime(60, 120)
            .Build("db");

        var dict = schema.Dictionaries[0];
        dict.Attributes.Should().HaveCount(3);
        dict.Attributes[1].DefaultExpression.Should().Be("0.0");
        dict.Attributes[2].IsInjective.Should().BeTrue();
        dict.Layout.Type.Should().Be("HASHED");
    }

    [Fact]
    public void Dictionary_WithTable_BuildsBoth()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("simple")
                .MergeTree()
                .OrderBy(e => e.Id)
            .Dictionary("codes")
                .PrimaryKey("id")
                .Attribute("val", "String")
                .SourceClickHouse("db", "src")
                .Flat()
                .Lifetime(0, 60)
            .Build("db");

        schema.Tables.Should().HaveCount(1);
        schema.Dictionaries.Should().HaveCount(1);
    }

    // --- New Engine tests ---

    [Fact]
    public void Engine_GraphiteMergeTree()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .GraphiteMergeTree("graphite_rollup")
                .OrderBy(e => e.Id)
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("GraphiteMergeTree");
        engine.EngineArgs.Should().BeEquivalentTo(["graphite_rollup"]);
    }

    [Fact]
    public void Engine_Log()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .Log()
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("Log");
        engine.EngineArgs.Should().BeNull();
        engine.OrderBy.Should().BeEmpty();
    }

    [Fact]
    public void Engine_StripeLog()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .StripeLog()
            .Build("db");

        schema.Tables[0].Engine.EngineName.Should().Be("StripeLog");
    }

    [Fact]
    public void Engine_TinyLog()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .TinyLog()
            .Build("db");

        schema.Tables[0].Engine.EngineName.Should().Be("TinyLog");
    }

    [Fact]
    public void Engine_Memory()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .Memory()
            .Build("db");

        schema.Tables[0].Engine.EngineName.Should().Be("Memory");
    }

    [Fact]
    public void Engine_Null()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .Null()
            .Build("db");

        schema.Tables[0].Engine.EngineName.Should().Be("Null");
    }

    [Fact]
    public void Engine_SetEngine()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .SetEngine()
                .OrderBy(e => e.Id)
            .Build("db");

        schema.Tables[0].Engine.EngineName.Should().Be("Set");
    }

    [Fact]
    public void Engine_Buffer()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .Buffer("default", "dest_table", 16, 10, 100, 10000, 1000000, 10000000, 100000000)
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("Buffer");
        engine.EngineArgs.Should().HaveCount(9);
        engine.EngineArgs![0].Should().Be("default");
        engine.EngineArgs[1].Should().Be("dest_table");
    }

    [Fact]
    public void Engine_Distributed()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .Distributed("cluster1", "default", "events", "rand()")
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("Distributed");
        engine.EngineArgs.Should().BeEquivalentTo(["cluster1", "default", "events", "rand()"]);
    }

    [Fact]
    public void Engine_Distributed_NoShardingKey()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .Distributed("cluster1", "default", "events")
            .Build("db");

        schema.Tables[0].Engine.EngineArgs.Should().BeEquivalentTo(["cluster1", "default", "events"]);
    }

    [Fact]
    public void Engine_Merge()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .Merge("default", "^events_")
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("Merge");
        engine.EngineArgs.Should().BeEquivalentTo(["default", "^events_"]);
    }

    [Fact]
    public void Engine_File()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .File("CSV")
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("File");
        engine.EngineArgs.Should().BeEquivalentTo(["CSV"]);
    }

    [Fact]
    public void Engine_Join()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .Join("ANY", "LEFT", "id")
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("Join");
        engine.EngineArgs.Should().BeEquivalentTo(["ANY", "LEFT", "id"]);
    }

    [Fact]
    public void Engine_EmbeddedRocksDB()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .EmbeddedRocksDB()
            .Build("db");

        schema.Tables[0].Engine.EngineName.Should().Be("EmbeddedRocksDB");
        schema.Tables[0].Engine.EngineArgs.Should().BeNull();
    }

    [Fact]
    public void Engine_EmbeddedRocksDB_WithTtl()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .EmbeddedRocksDB(ttl: 3600)
            .Build("db");

        schema.Tables[0].Engine.EngineArgs.Should().BeEquivalentTo(["3600"]);
    }

    [Fact]
    public void Engine_Url()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .Url("http://example.com/data", "CSV")
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("URL");
        engine.EngineArgs.Should().BeEquivalentTo(["http://example.com/data", "CSV"]);
    }

    [Fact]
    public void Engine_KeeperMap()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .KeeperMap("/keeper/my_table")
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("KeeperMap");
        engine.EngineArgs.Should().BeEquivalentTo(["/keeper/my_table"]);
    }

    [Fact]
    public void Engine_GenerateRandom()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .GenerateRandom(randomSeed: 42)
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("GenerateRandom");
        engine.EngineArgs.Should().BeEquivalentTo(["42"]);
    }

    [Fact]
    public void Engine_StructuredOverload()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .Engine("Kafka", "localhost:9092", "my_topic", "my_group", "JSONEachRow")
                .Setting("kafka_broker_list", "localhost:9092")
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("Kafka");
        engine.EngineArgs.Should().BeEquivalentTo(["localhost:9092", "my_topic", "my_group", "JSONEachRow"]);
        engine.Settings!["kafka_broker_list"].Should().Be("localhost:9092");
    }

    // --- Replicated tests ---

    [Fact]
    public void Replicated_MergeTree_DefaultPaths()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .ReplicatedMergeTree()
                .OrderBy(e => e.Id)
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("ReplicatedMergeTree");
        engine.EngineArgs.Should().HaveCount(2);
        engine.EngineArgs![0].Should().Be("/clickhouse/tables/{shard}/{database}/{table}");
        engine.EngineArgs[1].Should().Be("{replica}");
    }

    [Fact]
    public void Replicated_MergeTree_CustomPaths()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .ReplicatedMergeTree("/custom/path", "replica1")
                .OrderBy(e => e.Id)
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("ReplicatedMergeTree");
        engine.EngineArgs![0].Should().Be("/custom/path");
        engine.EngineArgs[1].Should().Be("replica1");
    }

    [Fact]
    public void Replicated_ReplacingMergeTree_PreservesArgs()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .ReplicatedReplacingMergeTree(e => e.Id)
                .OrderBy(e => e.Id)
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("ReplicatedReplacingMergeTree");
        engine.EngineArgs.Should().HaveCount(3);
        engine.EngineArgs![0].Should().Be("/clickhouse/tables/{shard}/{database}/{table}");
        engine.EngineArgs[1].Should().Be("{replica}");
        engine.EngineArgs[2].Should().Be("id");
    }

    [Fact]
    public void Replicated_AggregatingMergeTree()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .ReplicatedAggregatingMergeTree()
                .OrderBy(e => e.Id)
            .Build("db");

        schema.Tables[0].Engine.EngineName.Should().Be("ReplicatedAggregatingMergeTree");
    }

    [Fact]
    public void Replicated_CollapsingMergeTree()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .ReplicatedCollapsingMergeTree(e => e.Id)
                .OrderBy(e => e.Id)
            .Build("db");

        var engine = schema.Tables[0].Engine;
        engine.EngineName.Should().Be("ReplicatedCollapsingMergeTree");
        engine.EngineArgs.Should().HaveCount(3); // zoo, replica, sign
    }

    [Fact]
    public void Replicated_MergeTree_WithCluster()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .ReplicatedMergeTree(cluster: "prod")
                .OrderBy(e => e.Id)
            .Build("db");

        schema.Tables[0].OnCluster.Should().Be("prod");
    }

    [Fact]
    public void Replicated_MergeTree_ClusterIsNull_ByDefault()
    {
        var schema = new SchemaBuilder()
            .Table<SimpleEntity>("t")
                .ReplicatedMergeTree()
                .OrderBy(e => e.Id)
            .Build("db");

        schema.Tables[0].OnCluster.Should().BeNull();
    }

    // --- MaterializedView new engine tests ---

    [Fact]
    public void MaterializedView_CollapsingMergeTree()
    {
        var schema = new SchemaBuilder()
            .MaterializedView("mv")
                .CollapsingMergeTree("sign")
                .OrderBy("id")
                .SelectQuery("SELECT 1")
            .Build("db");

        var mv = schema.MaterializedViews[0];
        mv.Engine!.EngineName.Should().Be("CollapsingMergeTree");
        mv.Engine.EngineArgs.Should().BeEquivalentTo(["sign"]);
    }

    [Fact]
    public void MaterializedView_Memory()
    {
        var schema = new SchemaBuilder()
            .MaterializedView("mv")
                .Memory()
                .SelectQuery("SELECT 1")
            .Build("db");

        schema.MaterializedViews[0].Engine!.EngineName.Should().Be("Memory");
    }

    [Fact]
    public void MaterializedView_Null()
    {
        var schema = new SchemaBuilder()
            .MaterializedView("mv")
                .Null()
                .SelectQuery("SELECT 1")
            .Build("db");

        schema.MaterializedViews[0].Engine!.EngineName.Should().Be("Null");
    }

    [Fact]
    public void MaterializedView_Replicated()
    {
        var schema = new SchemaBuilder()
            .MaterializedView("mv")
                .ReplicatedMergeTree()
                .OrderBy("id")
                .SelectQuery("SELECT 1")
            .Build("db");

        schema.MaterializedViews[0].Engine!.EngineName.Should().Be("ReplicatedMergeTree");
    }

    [Fact]
    public void MaterializedView_Replicated_WithCluster()
    {
        var schema = new SchemaBuilder()
            .MaterializedView("mv")
                .ReplicatedMergeTree(cluster: "prod")
                .OrderBy("id")
                .SelectQuery("SELECT 1")
            .Build("db");

        schema.MaterializedViews[0].OnCluster.Should().Be("prod");
    }

    [Fact]
    public void MaterializedView_Setting()
    {
        var schema = new SchemaBuilder()
            .MaterializedView("mv")
                .MergeTree()
                .OrderBy("id")
                .Setting("index_granularity", "4096")
                .SelectQuery("SELECT 1")
            .Build("db");

        schema.MaterializedViews[0].Engine!.Settings!["index_granularity"].Should().Be("4096");
    }

    [Fact]
    public void MaterializedView_StructuredEngine()
    {
        var schema = new SchemaBuilder()
            .MaterializedView("mv")
                .Engine("Kafka", "localhost:9092")
                .SelectQuery("SELECT 1")
            .Build("db");

        var mv = schema.MaterializedViews[0];
        mv.Engine!.EngineName.Should().Be("Kafka");
        mv.Engine.EngineArgs.Should().BeEquivalentTo(["localhost:9092"]);
    }

    [Fact]
    public void MaterializedView_GraphiteMergeTree()
    {
        var schema = new SchemaBuilder()
            .MaterializedView("mv")
                .GraphiteMergeTree("graphite_rollup")
                .OrderBy("id")
                .SelectQuery("SELECT 1")
            .Build("db");

        var mv = schema.MaterializedViews[0];
        mv.Engine!.EngineName.Should().Be("GraphiteMergeTree");
        mv.Engine.EngineArgs.Should().BeEquivalentTo(["graphite_rollup"]);
    }

    [Fact]
    public void MaterializedView_VersionedCollapsingMergeTree()
    {
        var schema = new SchemaBuilder()
            .MaterializedView("mv")
                .VersionedCollapsingMergeTree("sign", "version")
                .OrderBy("id")
                .SelectQuery("SELECT 1")
            .Build("db");

        var mv = schema.MaterializedViews[0];
        mv.Engine!.EngineName.Should().Be("VersionedCollapsingMergeTree");
        mv.Engine.EngineArgs.Should().BeEquivalentTo(["sign", "version"]);
    }
}
