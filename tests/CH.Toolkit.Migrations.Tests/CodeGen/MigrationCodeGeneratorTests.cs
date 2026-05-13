using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using CH.Toolkit.Types;
using CH.Toolkit.Migrations.CodeGen;
using CH.Toolkit.Migrations.Diff;
using FluentAssertions;

namespace CH.Toolkit.Migrations.Tests.CodeGen;

public class MigrationCodeGeneratorTests
{
    private readonly MigrationCodeGenerator _generator = new();

    [Fact]
    public void GenerateCSharp_CreateTable_ContainsExpectedCalls()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "user_events",
                [
                    new ColumnSchema("event_id", new ChUuid()),
                    new ColumnSchema("user_id", new ChUInt64()),
                    new ColumnSchema("event_type", new ChLowCardinality(new ChString())),
                    new ColumnSchema("created_at", new ChDateTime64(3))
                ],
                new EngineSchema("MergeTree", OrderBy: ["user_id", "created_at", "event_id"],
                    PartitionBy: ["toYYYYMM(created_at)"])
            ))
        };

        var source = _generator.GenerateCSharp("AddUserEvents", "20260218143000", ops);

        source.Should().Contain("class AddUserEvents_20260218143000 : MigrationBase");
        source.Should().Contain("override string Id => \"20260218143000\"");
        source.Should().Contain("override string Name => \"AddUserEvents\"");
        source.Should().Contain("builder.CreateTable(\"user_events\"");
        source.Should().Contain(".Column(\"event_id\", \"UUID\")");
        source.Should().Contain(".Column(\"user_id\", \"UInt64\")");
        source.Should().Contain(".Column(\"event_type\", \"LowCardinality(String)\")");
        source.Should().Contain(".MergeTree()");
        source.Should().Contain(".OrderBy(\"user_id\", \"created_at\", \"event_id\")");
        source.Should().Contain(".PartitionBy(\"toYYYYMM(created_at)\")");
    }

    [Fact]
    public void GenerateCSharp_DropTable_ContainsDropCall()
    {
        var ops = new SchemaOperation[] { new DropTableOp("old_table") };
        var source = _generator.GenerateCSharp("RemoveOldTable", "20260218150000", ops);

        source.Should().Contain("builder.DropTable(\"old_table\")");
    }

    [Fact]
    public void GenerateCSharp_AddColumn_ContainsAddColumnCall()
    {
        var ops = new SchemaOperation[]
        {
            new AddColumnOp("events", new ColumnSchema("status", new ChString()))
        };

        var source = _generator.GenerateCSharp("AddStatus", "20260218160000", ops);
        source.Should().Contain("builder.AddColumn(\"events\", \"status\", \"String\")");
    }

    [Fact]
    public void GenerateCSharp_DropColumn_ContainsDropColumnCall()
    {
        var ops = new SchemaOperation[]
        {
            new DropColumnOp("events", "old_col")
        };

        var source = _generator.GenerateCSharp("RemoveOldCol", "20260218170000", ops);
        source.Should().Contain("builder.DropColumn(\"events\", \"old_col\")");
    }

    [Fact]
    public void GenerateCSharp_RenameColumn()
    {
        var ops = new SchemaOperation[]
        {
            new RenameColumnOp("events", "old_name", "new_name")
        };

        var source = _generator.GenerateCSharp("RenameCol", "20260218180000", ops);
        source.Should().Contain("builder.RenameColumn(\"events\", \"old_name\", \"new_name\")");
    }

    [Fact]
    public void GenerateCSharp_ForwardOnly_DoesNotEmitDownMethod()
    {
        // CH.Toolkit is forward-only — the generator emits Migrate() and nothing else.
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema("t",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("MergeTree", OrderBy: ["id"]))),
            new AddColumnOp("existing", new ColumnSchema("new_col", new ChString()))
        };

        var source = _generator.GenerateCSharp("Test", "20260218190000", ops);

        source.Should().Contain("public override void Migrate(MigrationBuilder builder)");
        source.Should().NotContain("override void Down(",
            "forward-only migrations: Down() is no longer part of the API surface");
        source.Should().NotContain("override void Up(",
            "Up() has been renamed to Migrate()");
    }

    [Fact]
    public void GenerateSqlPreview_CreateTable_ContainsCreateStatement()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "events",
                [
                    new ColumnSchema("id", new ChUInt64()),
                    new ColumnSchema("name", new ChString())
                ],
                new EngineSchema("MergeTree", OrderBy: ["id"])
            ))
        };

        var sql = _generator.GenerateSqlPreview(ops, new DdlOptions());

        sql.Should().Contain("CREATE TABLE");
        sql.Should().Contain("events");
        sql.Should().Contain("ENGINE = MergeTree()");
        sql.Should().Contain("ORDER BY (id)");
        sql.Should().Contain("-- SQL Preview");
    }

    [Fact]
    public void GenerateSqlPreview_OnCluster()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "events",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("MergeTree", OrderBy: ["id"])
            ))
        };

        var sql = _generator.GenerateSqlPreview(ops, new DdlOptions { ClusterName = "prod" });
        sql.Should().Contain("ON CLUSTER 'prod'");
    }

    [Fact]
    public void GenerateSqlPreview_DropTable()
    {
        var ops = new SchemaOperation[] { new DropTableOp("old_table") };
        var sql = _generator.GenerateSqlPreview(ops, new DdlOptions());
        sql.Should().Contain("DROP TABLE");
        sql.Should().Contain("old_table");
    }

    [Fact]
    public void GenerateSqlPreview_AlterTable_AddColumn()
    {
        var ops = new SchemaOperation[]
        {
            new AddColumnOp("events", new ColumnSchema("status", new ChString()))
        };

        var sql = _generator.GenerateSqlPreview(ops, new DdlOptions());
        sql.Should().Contain("ALTER TABLE");
        sql.Should().Contain("ADD COLUMN status String");
    }

    [Fact]
    public void GenerateCSharp_AddIndex()
    {
        var ops = new SchemaOperation[]
        {
            new AddIndexOp("events", new SkippingIndexDef("idx_name", "name", "set(100)", 4))
        };

        var source = _generator.GenerateCSharp("AddIndex", "20260218200000", ops);
        source.Should().Contain("builder.AddIndex(\"events\", \"idx_name\", \"name\", \"set(100)\", 4)");
    }

    [Fact]
    public void GenerateCSharp_DropIndex()
    {
        var ops = new SchemaOperation[]
        {
            new DropIndexOp("events", "idx_name")
        };

        var source = _generator.GenerateCSharp("DropIndex", "20260218210000", ops);
        source.Should().Contain("builder.DropIndex(\"events\", \"idx_name\")");
    }

    // --- GenerateMigrationSet tests ---

    [Fact]
    public void GenerateMigrationSet_SingleOp_ProducesSingleFile()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "user_events",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("MergeTree", OrderBy: ["id"])))
        };

        var set = _generator.GenerateMigrationSet("Init", "20260219120000", ops, new DdlOptions());

        set.Migrations.Should().HaveCount(1);
        set.Migrations[0].CSharpSource.Should().Contain("CreateTable");
        set.CombinedSqlPreview.Should().Contain("CREATE TABLE");
    }

    [Fact]
    public void GenerateMigrationSet_MultipleOps_ProducesFilePerOp()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "events",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("MergeTree", OrderBy: ["id"]))),
            new AddColumnOp("events", new ColumnSchema("status", new ChString())),
            new AddIndexOp("events", new SkippingIndexDef("idx_status", "status", "set(100)", 4))
        };

        var set = _generator.GenerateMigrationSet("Evolve", "20260219120000", ops, new DdlOptions());

        set.Migrations.Should().HaveCount(3);
        set.Migrations[0].CSharpSource.Should().Contain("CreateTable");
        set.Migrations[1].CSharpSource.Should().Contain("AddColumn");
        set.Migrations[2].CSharpSource.Should().Contain("AddIndex");
    }

    [Fact]
    public void GenerateMigrationSet_StepIds_AreSequential()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "events",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("MergeTree", OrderBy: ["id"]))),
            new AddColumnOp("events", new ColumnSchema("status", new ChString())),
            new DropIndexOp("events", "idx_old")
        };

        var set = _generator.GenerateMigrationSet("Test", "20260219120000", ops, new DdlOptions());

        set.Migrations[0].MigrationId.Should().Be("20260219120000_001");
        set.Migrations[1].MigrationId.Should().Be("20260219120000_002");
        set.Migrations[2].MigrationId.Should().Be("20260219120000_003");
    }

    [Fact]
    public void GenerateMigrationSet_FileNames_IncludeDescription()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "user_events",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("MergeTree", OrderBy: ["id"]))),
            new AddColumnOp("events", new ColumnSchema("source_url", new ChString()))
        };

        var set = _generator.GenerateMigrationSet("Init", "20260219120000", ops, new DdlOptions());

        set.Migrations[0].FileName.Should().Be("20260219120000_001_CreateUserEventsTable.cs");
        set.Migrations[1].FileName.Should().Be("20260219120000_002_AddColumnSourceUrl.cs");
    }

    [Theory]
    [InlineData(typeof(CreateTableOp), "CreateEventsTable")]
    [InlineData(typeof(DropTableOp), "DropEventsTable")]
    [InlineData(typeof(AddColumnOp), "AddColumnStatus")]
    [InlineData(typeof(DropColumnOp), "DropColumnStatus")]
    [InlineData(typeof(AlterColumnOp), "AlterColumnStatus")]
    [InlineData(typeof(RenameColumnOp), "RenameColumnOldNameToNewName")]
    [InlineData(typeof(AddIndexOp), "AddIndexIdxStatus")]
    [InlineData(typeof(DropIndexOp), "DropIndexIdxStatus")]
    [InlineData(typeof(AddProjectionOp), "AddProjectionProjAgg")]
    [InlineData(typeof(DropProjectionOp), "DropProjectionProjAgg")]
    [InlineData(typeof(ModifyOrderByOp), "ModifyOrderByEvents")]
    [InlineData(typeof(ModifyTtlOp), "ModifyTtlEvents")]
    [InlineData(typeof(ModifySettingOp), "ModifySettingIndexGranularity")]
    [InlineData(typeof(ModifyTableCommentOp), "ModifyCommentEvents")]
    [InlineData(typeof(ModifyColumnCommentOp), "ModifyColumnCommentStatus")]
    [InlineData(typeof(RawSqlOp), "RawSql")]
    [InlineData(typeof(CreateMaterializedViewOp), "CreateMvDailyMaterializedView")]
    [InlineData(typeof(DropMaterializedViewOp), "DropMvDailyMaterializedView")]
    [InlineData(typeof(AlterMaterializedViewOp), "AlterMvDailyMaterializedView")]
    [InlineData(typeof(CreateDictionaryOp), "CreateCountryCodesDictionary")]
    [InlineData(typeof(DropDictionaryOp), "DropCountryCodesDictionary")]
    public void DescribeOperation_AllOpTypes(Type opType, string expectedDescription)
    {
        var op = CreateOpForType(opType);
        MigrationCodeGenerator.DescribeOperation(op).Should().Be(expectedDescription);
    }

    [Theory]
    [InlineData("user_event", "UserEvent")]
    [InlineData("created_at", "CreatedAt")]
    [InlineData("id", "Id")]
    [InlineData("index_granularity", "IndexGranularity")]
    public void PascalCase_Converts(string input, string expected)
    {
        NamingConventions.PascalCase(input).Should().Be(expected);
    }

    // --- Materialized View tests ---

    [Fact]
    public void GenerateCSharp_CreateMaterializedView_ProducesCorrectCode()
    {
        var ops = new SchemaOperation[]
        {
            new CreateMaterializedViewOp(new MaterializedViewSchema(
                "mv_daily", "SELECT toDate(ts) AS day, count() AS cnt FROM events GROUP BY day",
                TargetTable: "events_daily"))
        };

        var source = _generator.GenerateCSharp("AddMvDaily", "20260219120000", ops);
        source.Should().Contain("builder.CreateMaterializedView(\"mv_daily\"");
        source.Should().Contain(".ToTable(\"events_daily\")");
    }

    [Fact]
    public void GenerateCSharp_DropMaterializedView_ProducesCorrectCode()
    {
        var ops = new SchemaOperation[] { new DropMaterializedViewOp("mv_daily") };
        var source = _generator.GenerateCSharp("DropMvDaily", "20260219130000", ops);

        source.Should().Contain("builder.DropMaterializedView(\"mv_daily\")");
    }

    // --- Dictionary tests ---

    [Fact]
    public void GenerateCSharp_CreateDictionary_ProducesCorrectCode()
    {
        var ops = new SchemaOperation[]
        {
            new CreateDictionaryOp(new DictionarySchema(
                "country_codes", ["id"],
                [new DictionaryAttribute("name", new ChString())],
                new DictionarySourceConfig("CLICKHOUSE", new Dictionary<string, string>
                {
                    ["DB"] = "db", ["TABLE"] = "countries"
                }),
                new DictionaryLayout("FLAT"),
                new DictionaryLifetime(0, 300)))
        };

        var source = _generator.GenerateCSharp("AddCountryCodes", "20260219120000", ops);
        source.Should().Contain("builder.CreateDictionary(\"country_codes\"");
        source.Should().Contain(".PrimaryKey(\"id\")");
        source.Should().Contain(".Attribute(\"name\", \"String\")");
        source.Should().Contain(".Lifetime(0, 300)");
    }

    [Fact]
    public void GenerateSqlPreview_CreateDictionary_ProducesValidSql()
    {
        var ops = new SchemaOperation[]
        {
            new CreateDictionaryOp(new DictionarySchema(
                "country_codes", ["id"],
                [new DictionaryAttribute("name", new ChString())],
                new DictionarySourceConfig("CLICKHOUSE", new Dictionary<string, string>
                {
                    ["DB"] = "db", ["TABLE"] = "countries"
                }),
                new DictionaryLayout("FLAT"),
                new DictionaryLifetime(0, 300)))
        };

        var sql = _generator.GenerateSqlPreview(ops, new DdlOptions());
        sql.Should().Contain("CREATE DICTIONARY");
        sql.Should().Contain("country_codes");
        sql.Should().Contain("LAYOUT(FLAT())");
    }

    [Fact]
    public void GenerateSqlPreview_CreateMaterializedView_ProducesValidSql()
    {
        var ops = new SchemaOperation[]
        {
            new CreateMaterializedViewOp(new MaterializedViewSchema(
                "mv_daily", "SELECT 1",
                Engine: new EngineSchema("SummingMergeTree", OrderBy: ["id"])))
        };

        var sql = _generator.GenerateSqlPreview(ops, new DdlOptions());
        sql.Should().Contain("CREATE MATERIALIZED VIEW");
        sql.Should().Contain("ENGINE = SummingMergeTree()");
    }

    // --- New engine codegen tests ---

    [Fact]
    public void GenerateCSharp_CreateTable_MemoryEngine_SkipsOrderBy()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "tmp",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("Memory", OrderBy: [])))
        };

        var source = _generator.GenerateCSharp("AddTmp", "20260220120000", ops);
        source.Should().Contain(".Memory()");
        source.Should().NotContain(".OrderBy(");
    }

    [Fact]
    public void GenerateCSharp_CreateTable_LogEngine()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "logs",
                [new ColumnSchema("msg", new ChString())],
                new EngineSchema("Log", OrderBy: [])))
        };

        var source = _generator.GenerateCSharp("AddLogs", "20260220120000", ops);
        source.Should().Contain(".Log()");
    }

    [Fact]
    public void GenerateCSharp_CreateTable_ReplicatedMergeTree()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "events",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("ReplicatedMergeTree",
                    EngineArgs: ["/clickhouse/tables/{shard}/{database}/{table}", "{replica}"],
                    OrderBy: ["id"])))
        };

        var source = _generator.GenerateCSharp("AddEvents", "20260220120000", ops);
        source.Should().Contain(".ReplicatedMergeTree(");
        source.Should().NotContain(".Replicated(");
    }

    [Fact]
    public void GenerateCSharp_CreateTable_ReplicatedReplacingMergeTree()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "events",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("ReplicatedReplacingMergeTree",
                    EngineArgs: ["/zoo", "r1", "ver"],
                    OrderBy: ["id"])))
        };

        var source = _generator.GenerateCSharp("AddEvents", "20260220120000", ops);
        source.Should().Contain(".ReplicatedReplacingMergeTree(\"/zoo\", \"r1\", \"ver\")");
        source.Should().NotContain(".Replicated(");
    }

    [Fact]
    public void GenerateCSharp_CreateTable_CollapsingMergeTree()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "events",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("CollapsingMergeTree",
                    EngineArgs: ["sign"],
                    OrderBy: ["id"])))
        };

        var source = _generator.GenerateCSharp("AddEvents", "20260220120000", ops);
        source.Should().Contain(".CollapsingMergeTree(\"sign\")");
    }

    [Fact]
    public void GenerateCSharp_CreateTable_UnknownEngineWithArgs_UsesStructuredOverload()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "kafka_queue",
                [new ColumnSchema("msg", new ChString())],
                new EngineSchema("Kafka",
                    EngineArgs: ["localhost:9092", "topic1", "group1", "JSONEachRow"],
                    OrderBy: [])))
        };

        var source = _generator.GenerateCSharp("AddKafka", "20260220120000", ops);
        source.Should().Contain(".Engine(\"Kafka\", \"localhost:9092\", \"topic1\", \"group1\", \"JSONEachRow\")");
    }

    [Fact]
    public void GenerateCSharp_CreateTable_SetEngine()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "ip_set",
                [new ColumnSchema("ip", new ChString())],
                new EngineSchema("Set", OrderBy: [])))
        };

        var source = _generator.GenerateCSharp("AddIpSet", "20260220120000", ops);
        source.Should().Contain(".SetEngine()");
    }

    [Fact]
    public void GenerateCSharp_CreateTable_WithSettings()
    {
        var settings = new Dictionary<string, string> { { "index_granularity", "4096" } };
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "events",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("MergeTree", OrderBy: ["id"], Settings: settings)))
        };

        var source = _generator.GenerateCSharp("AddEvents", "20260220120000", ops);
        source.Should().Contain(".Setting(\"index_granularity\", \"4096\")");
    }

    private static SchemaOperation CreateOpForType(Type opType) => opType.Name switch
    {
        nameof(CreateTableOp) => new CreateTableOp(new TableSchema("events",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"]))),
        nameof(DropTableOp) => new DropTableOp("events"),
        nameof(AddColumnOp) => new AddColumnOp("events", new ColumnSchema("status", new ChString())),
        nameof(DropColumnOp) => new DropColumnOp("events", "status"),
        nameof(AlterColumnOp) => new AlterColumnOp("events",
            new ColumnSchema("status", new ChString()),
            new ColumnSchema("status", new ChUInt32())),
        nameof(RenameColumnOp) => new RenameColumnOp("events", "old_name", "new_name"),
        nameof(AddIndexOp) => new AddIndexOp("events",
            new SkippingIndexDef("idx_status", "status", "set(100)", 4)),
        nameof(DropIndexOp) => new DropIndexOp("events", "idx_status"),
        nameof(AddProjectionOp) => new AddProjectionOp("events",
            new ProjectionDef("proj_agg", "SELECT count() GROUP BY status")),
        nameof(DropProjectionOp) => new DropProjectionOp("events", "proj_agg"),
        nameof(ModifyOrderByOp) => new ModifyOrderByOp("events", ["id", "created_at"]),
        nameof(ModifyTtlOp) => new ModifyTtlOp("events", [new TtlClause("created_at", "DELETE")]),
        nameof(ModifySettingOp) => new ModifySettingOp("events", "index_granularity", "8192"),
        nameof(ModifyTableCommentOp) => new ModifyTableCommentOp("events", "test comment"),
        nameof(ModifyColumnCommentOp) => new ModifyColumnCommentOp("events", "status", "test comment"),
        nameof(RawSqlOp) => new RawSqlOp("SELECT 1"),
        nameof(CreateMaterializedViewOp) => new CreateMaterializedViewOp(
            new MaterializedViewSchema("mv_daily", "SELECT 1", TargetTable: "t1")),
        nameof(DropMaterializedViewOp) => new DropMaterializedViewOp("mv_daily"),
        nameof(AlterMaterializedViewOp) => new AlterMaterializedViewOp("mv_daily",
            new MaterializedViewSchema("mv_daily", "SELECT 1", TargetTable: "t1"),
            new MaterializedViewSchema("mv_daily", "SELECT 2", TargetTable: "t1")),
        nameof(CreateDictionaryOp) => new CreateDictionaryOp(new DictionarySchema(
            "country_codes", ["id"],
            [new DictionaryAttribute("name", new ChString())],
            new DictionarySourceConfig("CLICKHOUSE", new Dictionary<string, string> { ["DB"] = "db", ["TABLE"] = "t" }),
            new DictionaryLayout("FLAT"),
            new DictionaryLifetime(0, 300))),
        nameof(DropDictionaryOp) => new DropDictionaryOp("country_codes"),
        _ => throw new ArgumentException($"Unknown op type: {opType.Name}")
    };
}
