using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;
using ClickHouseSharp.Schema.CodeGen;
using FluentAssertions;

namespace ClickHouseSharp.Schema.Tests.CodeGen;

public class ScaffoldGeneratorTests
{
    private readonly ScaffoldGenerator _generator = new();

    private static TableSchema MakeTable(string name, params ColumnSchema[] columns) =>
        new(name, columns, new EngineSchema("MergeTree", OrderBy: [columns[0].Name]));

    [Fact]
    public void Generate_SingleTable_ProducesPocoFile()
    {
        var schema = new DatabaseSchema("test", [
            MakeTable("user_events",
                new ColumnSchema("event_id", new ChUuid()),
                new ColumnSchema("user_id", new ChUInt64()))
        ]);

        var result = _generator.Generate(schema);

        result.Files.Should().HaveCount(1);
        result.Files[0].FileName.Should().Be("UserEvents.cs");
        result.Files[0].Content.Should().Contain("public class UserEvents");
        result.Files[0].Content.Should().Contain("public Guid EventId { get; set; }");
        result.Files[0].Content.Should().Contain("public ulong UserId { get; set; }");
    }

    [Fact]
    public void Generate_SnakeCaseColumns_ConvertsToPascalCase()
    {
        var schema = new DatabaseSchema("test", [
            MakeTable("events",
                new ColumnSchema("created_at", new ChDateTime()),
                new ColumnSchema("event_name", new ChString()))
        ]);

        var result = _generator.Generate(schema);

        result.Files[0].Content.Should().Contain("public DateTime CreatedAt { get; set; }");
        result.Files[0].Content.Should().Contain("public string EventName { get; set; }");
    }

    [Fact]
    public void Generate_NullableColumn_ProducesNullableProperty()
    {
        var schema = new DatabaseSchema("test", [
            MakeTable("events",
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("description", new ChNullable(new ChString())),
                new ColumnSchema("count", new ChNullable(new ChInt32())))
        ]);

        var result = _generator.Generate(schema);

        result.Files[0].Content.Should().Contain("public string Description { get; set; }");
        result.Files[0].Content.Should().Contain("public int? Count { get; set; }");
    }

    [Fact]
    public void Generate_LowCardinalityString_MapsToString()
    {
        var schema = new DatabaseSchema("test", [
            MakeTable("events",
                new ColumnSchema("status", new ChLowCardinality(new ChString())))
        ]);

        var result = _generator.Generate(schema);

        result.Files[0].Content.Should().Contain("public string Status { get; set; }");
    }

    [Fact]
    public void Generate_MultipleTables_ProducesMultipleFiles()
    {
        var schema = new DatabaseSchema("test", [
            MakeTable("users", new ColumnSchema("user_id", new ChUInt64())),
            MakeTable("events", new ColumnSchema("event_id", new ChUuid()))
        ]);

        var result = _generator.Generate(schema);

        result.Files.Should().HaveCount(2);
        result.Files[0].FileName.Should().Be("Users.cs");
        result.Files[1].FileName.Should().Be("Events.cs");
    }

    [Fact]
    public void Generate_WithSchemaBuilder_ProducesBuilderConfig()
    {
        var schema = new DatabaseSchema("test", [
            MakeTable("events",
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("name", new ChString()))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));

        result.Files.Should().HaveCount(2);
        var builderFile = result.Files.First(f => f.FileName == "SchemaBuilderConfiguration.cs");
        builderFile.Content.Should().Contain("public static SchemaBuilder Configure()");
        builderFile.Content.Should().Contain("builder.Table<Events>(\"events\")");
        builderFile.Content.Should().Contain(".MergeTree()");
    }

    [Fact]
    public void Generate_WithoutSchemaBuilder_SkipsBuilderFile()
    {
        var schema = new DatabaseSchema("test", [
            MakeTable("events", new ColumnSchema("id", new ChUInt64()))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: false));

        result.Files.Should().HaveCount(1);
        result.Files.Should().NotContain(f => f.FileName == "SchemaBuilderConfiguration.cs");
    }

    [Fact]
    public void Generate_AllColumnTypes_MapsCorrectly()
    {
        var schema = new DatabaseSchema("test", [
            MakeTable("all_types",
                new ColumnSchema("col_bool", new ChBool()),
                new ColumnSchema("col_uint8", new ChUInt8()),
                new ColumnSchema("col_int32", new ChInt32()),
                new ColumnSchema("col_int64", new ChInt64()),
                new ColumnSchema("col_float32", new ChFloat32()),
                new ColumnSchema("col_float64", new ChFloat64()),
                new ColumnSchema("col_decimal", new ChDecimal(18, 4)),
                new ColumnSchema("col_string", new ChString()),
                new ColumnSchema("col_date", new ChDate()),
                new ColumnSchema("col_datetime", new ChDateTime()),
                new ColumnSchema("col_datetime64", new ChDateTime64(3)),
                new ColumnSchema("col_uuid", new ChUuid()),
                new ColumnSchema("col_array", new ChArray(new ChString())),
                new ColumnSchema("col_nullable_int", new ChNullable(new ChInt32())),
                new ColumnSchema("col_low_card", new ChLowCardinality(new ChString())))
        ]);

        var result = _generator.Generate(schema);
        var content = result.Files[0].Content;

        content.Should().Contain("public bool ColBool { get; set; }");
        content.Should().Contain("public byte ColUint8 { get; set; }");
        content.Should().Contain("public int ColInt32 { get; set; }");
        content.Should().Contain("public long ColInt64 { get; set; }");
        content.Should().Contain("public float ColFloat32 { get; set; }");
        content.Should().Contain("public double ColFloat64 { get; set; }");
        content.Should().Contain("public decimal ColDecimal { get; set; }");
        content.Should().Contain("public string ColString { get; set; }");
        content.Should().Contain("public DateOnly ColDate { get; set; }");
        content.Should().Contain("public DateTime ColDatetime { get; set; }");
        content.Should().Contain("public DateTimeOffset ColDatetime64 { get; set; }");
        content.Should().Contain("public Guid ColUuid { get; set; }");
        content.Should().Contain("public string[] ColArray { get; set; }");
        content.Should().Contain("public int? ColNullableInt { get; set; }");
        content.Should().Contain("public string ColLowCard { get; set; }");
    }

    [Fact]
    public void Generate_SchemaBuilder_OrderByLambda_SingleColumn()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("event_id", new ChUInt64()),
                new ColumnSchema("name", new ChString())
            ], new EngineSchema("MergeTree", OrderBy: ["event_id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".OrderBy(x => x.EventId)");
    }

    [Fact]
    public void Generate_SchemaBuilder_OrderByLambda_MultipleColumns()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("user_id", new ChUInt64()),
                new ColumnSchema("created_at", new ChDateTime())
            ], new EngineSchema("MergeTree", OrderBy: ["user_id", "created_at"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".OrderBy(x => new { x.UserId, x.CreatedAt })");
    }

    [Fact]
    public void Generate_SchemaBuilder_PartitionBy_SimpleColumn()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("event_id", new ChUInt64()),
                new ColumnSchema("date_col", new ChDate())
            ], new EngineSchema("MergeTree", OrderBy: ["event_id"], PartitionBy: ["date_col"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".PartitionBy(x => x.DateCol)");
    }

    [Fact]
    public void Generate_SchemaBuilder_PartitionBy_ComplexExpression_EmitsTodo()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("event_id", new ChUInt64()),
                new ColumnSchema("created_at", new ChDateTime())
            ], new EngineSchema("MergeTree", OrderBy: ["event_id"], PartitionBy: ["toYYYYMM(created_at)"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain("// TODO: PartitionBy expression: toYYYYMM(created_at)");
    }

    [Fact]
    public void Generate_SchemaBuilder_PrimaryKeyAndSampleBy()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("user_id", new ChUInt64()),
                new ColumnSchema("event_id", new ChUInt64())
            ], new EngineSchema("MergeTree", OrderBy: ["user_id", "event_id"],
                PrimaryKey: "user_id", SampleBy: "event_id"))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".PrimaryKey(x => x.UserId)");
        content.Should().Contain(".SampleBy(x => x.EventId)");
    }

    [Fact]
    public void Generate_SchemaBuilder_TtlClauses()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("created_at", new ChDateTime())
            ], new EngineSchema("MergeTree", OrderBy: ["id"],
                Ttl: [
                    new TtlClause("created_at + INTERVAL 30 DAY", "DELETE"),
                    new TtlClause("created_at + INTERVAL 90 DAY")
                ]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Ttl(\"created_at + INTERVAL 30 DAY\", \"DELETE\")");
        content.Should().Contain(".Ttl(\"created_at + INTERVAL 90 DAY\")");
    }

    [Fact]
    public void Generate_SchemaBuilder_IndexesAndProjections()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("status", new ChString())
            ], new EngineSchema("MergeTree", OrderBy: ["id"]),
            Indexes: [new SkippingIndexDef("idx_status", "status", "set(100)", 4)],
            Projections: [new ProjectionDef("proj_count", "SELECT status, count() GROUP BY status")])
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Index(\"idx_status\", \"status\", \"set(100)\", 4)");
        content.Should().Contain(".Projection(\"proj_count\", \"SELECT status, count() GROUP BY status\")");
    }

    [Fact]
    public void Generate_SchemaBuilder_Settings()
    {
        var settings = new Dictionary<string, string> { { "index_granularity", "8192" } };
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64())
            ], new EngineSchema("MergeTree", OrderBy: ["id"], Settings: settings))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Setting(\"index_granularity\", \"8192\")");
    }

    [Fact]
    public void Generate_SchemaBuilder_TableComment()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64())
            ], new EngineSchema("MergeTree", OrderBy: ["id"]), Comment: "Event log table")
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Comment(\"Event log table\")");
    }

    [Fact]
    public void Generate_SchemaBuilder_EngineWithArgs_UsesRawEngine()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("ver", new ChUInt64())
            ], new EngineSchema("ReplacingMergeTree", EngineArgs: ["ver"], OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Engine(\"ReplacingMergeTree(ver)\")");
    }

    [Fact]
    public void Generate_SchemaBuilder_EngineNoArgs_UsesMethod()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64())
            ], new EngineSchema("ReplacingMergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".ReplacingMergeTree()");
    }

    [Fact]
    public void Generate_SchemaBuilder_UnknownEngine_UsesRawEngine()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64())
            ], new EngineSchema("SomeCustomEngine", OrderBy: []))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Engine(\"SomeCustomEngine\")");
    }

    [Fact]
    public void Generate_SchemaBuilder_TinyLogEngine_UsesNamedMethod()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64())
            ], new EngineSchema("TinyLog", OrderBy: []))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".TinyLog()");
    }

    [Fact]
    public void Generate_SchemaBuilder_ColumnOverride_Codec()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("data", new ChString(), Codec: "ZSTD(3)")
            ], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Column(x => x.Data).Codec(\"ZSTD(3)\").Table");
    }

    [Fact]
    public void Generate_SchemaBuilder_ColumnOverride_DefaultExpression()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("created_at", new ChDateTime(),
                    Default: new ColumnDefault(ColumnDefaultKind.Default, "now()"))
            ], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Column(x => x.CreatedAt).Default(\"now()\").Table");
    }

    [Fact]
    public void Generate_SchemaBuilder_ColumnOverride_Materialized()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("hash", new ChUInt64(),
                    Default: new ColumnDefault(ColumnDefaultKind.Materialized, "sipHash64(id)"))
            ], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Column(x => x.Hash).Materialized(\"sipHash64(id)\").Table");
    }

    [Fact]
    public void Generate_SchemaBuilder_ColumnOverride_LowCardinalityString()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("status", new ChLowCardinality(new ChString()))
            ], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Column(x => x.Status).LowCardinalityString().Table");
    }

    [Fact]
    public void Generate_SchemaBuilder_ColumnOverride_ColumnComment()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("note", new ChString(), Comment: "User note")
            ], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Column(x => x.Note).Comment(\"User note\").Table");
    }

    [Fact]
    public void Generate_SchemaBuilder_ColumnOverride_ColumnTtl()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("old_data", new ChString(), TtlExpression: "created_at + INTERVAL 30 DAY")
            ], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Column(x => x.OldData).Ttl(\"created_at + INTERVAL 30 DAY\").Table");
    }

    [Fact]
    public void Generate_SchemaBuilder_ColumnOverride_MultipleOverrides()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("data", new ChString(), Codec: "ZSTD(3)", Comment: "payload")
            ], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Column(x => x.Data).Codec(\"ZSTD(3)\").Comment(\"payload\").Table");
    }

    [Fact]
    public void Generate_SchemaBuilder_ColumnWithNoOverrides_Skipped()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("name", new ChString())
            ], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().NotContain(".Column(x => x.Id)");
        content.Should().NotContain(".Column(x => x.Name)");
    }

    [Fact]
    public void Generate_SchemaBuilder_MaterializedView()
    {
        var schema = new DatabaseSchema("test",
            Tables: [
                new TableSchema("events", [
                    new ColumnSchema("id", new ChUInt64())
                ], new EngineSchema("MergeTree", OrderBy: ["id"]))
            ],
            MaterializedViews: [
                new MaterializedViewSchema("events_daily",
                    SelectQuery: "SELECT count() as cnt FROM events",
                    TargetTable: "events_summary",
                    Comment: "Daily aggregation")
            ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain("builder.MaterializedView(\"events_daily\")");
        content.Should().Contain(".SelectQuery(\"SELECT count() as cnt FROM events\")");
        content.Should().Contain(".ToTable(\"events_summary\")");
        content.Should().Contain(".Comment(\"Daily aggregation\")");
    }

    [Fact]
    public void Generate_SchemaBuilder_MaterializedView_Populate()
    {
        var schema = new DatabaseSchema("test",
            Tables: [
                new TableSchema("events", [
                    new ColumnSchema("id", new ChUInt64())
                ], new EngineSchema("MergeTree", OrderBy: ["id"]))
            ],
            MaterializedViews: [
                new MaterializedViewSchema("events_mv",
                    SelectQuery: "SELECT * FROM events",
                    Populate: true)
            ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Populate()");
    }

    [Fact]
    public void Generate_SchemaBuilder_Dictionary()
    {
        var schema = new DatabaseSchema("test",
            Tables: [],
            Dictionaries: [
                new DictionarySchema(
                    "country_codes",
                    PrimaryKeys: ["code"],
                    Attributes: [
                        new DictionaryAttribute("name", new ChString()),
                        new DictionaryAttribute("population", new ChUInt64(), DefaultExpression: "0")
                    ],
                    Source: new DictionarySourceConfig("CLICKHOUSE",
                        new Dictionary<string, string> { { "db", "default" }, { "table", "countries" } }),
                    Layout: new DictionaryLayout("HASHED"),
                    Lifetime: new DictionaryLifetime(0, 3600),
                    Comment: "Country lookup")
            ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain("builder.Dictionary(\"country_codes\")");
        content.Should().Contain(".PrimaryKey(\"code\")");
        content.Should().Contain(".Attribute(\"name\", \"String\")");
        content.Should().Contain(".Attribute(\"population\", \"UInt64\", \"0\")");
        content.Should().Contain(".Source(\"CLICKHOUSE\"");
        content.Should().Contain(".Layout(\"HASHED\")");
        content.Should().Contain(".Lifetime(0, 3600)");
        content.Should().Contain(".Comment(\"Country lookup\")");
    }

    [Fact]
    public void Generate_SchemaBuilder_FullTableConfig()
    {
        // Comprehensive test: table with all supported features
        var settings = new Dictionary<string, string> { { "index_granularity", "4096" } };
        var schema = new DatabaseSchema("test", [
            new TableSchema("user_events", [
                new ColumnSchema("user_id", new ChUInt64()),
                new ColumnSchema("event_id", new ChUuid()),
                new ColumnSchema("created_at", new ChDateTime()),
                new ColumnSchema("status", new ChLowCardinality(new ChString()), Codec: "LZ4"),
                new ColumnSchema("data", new ChString(),
                    Default: new ColumnDefault(ColumnDefaultKind.Default, "''"),
                    Comment: "payload")
            ], new EngineSchema("MergeTree",
                OrderBy: ["user_id", "event_id"],
                PartitionBy: ["created_at"],
                PrimaryKey: "user_id",
                Ttl: [new TtlClause("created_at + INTERVAL 90 DAY", "DELETE")],
                Settings: settings),
            Indexes: [new SkippingIndexDef("idx_status", "status", "set(100)", 4)],
            Projections: [new ProjectionDef("proj_user", "SELECT user_id, count() GROUP BY user_id")],
            Comment: "User event log")
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain("builder.Table<UserEvents>(\"user_events\")");
        content.Should().Contain(".MergeTree()");
        content.Should().Contain(".OrderBy(x => new { x.UserId, x.EventId })");
        content.Should().Contain(".PartitionBy(x => x.CreatedAt)");
        content.Should().Contain(".PrimaryKey(x => x.UserId)");
        content.Should().Contain(".Ttl(\"created_at + INTERVAL 90 DAY\", \"DELETE\")");
        content.Should().Contain(".Index(\"idx_status\", \"status\", \"set(100)\", 4)");
        content.Should().Contain(".Projection(\"proj_user\"");
        content.Should().Contain(".Setting(\"index_granularity\", \"4096\")");
        content.Should().Contain(".Comment(\"User event log\")");
        content.Should().Contain(".Column(x => x.Status).LowCardinalityString().Codec(\"LZ4\").Table");
        content.Should().Contain(".Column(x => x.Data).Default(\"''\").Comment(\"payload\").Table");
    }

    [Fact]
    public void Generate_SchemaBuilder_ColumnOverride_FixedString()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("hash", new ChFixedString(32))
            ], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Column(x => x.Hash).FixedString(32).Table");
    }

    [Fact]
    public void Generate_SchemaBuilder_ColumnOverride_DateTime64()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("ts", new ChDateTime64(6, "UTC"))
            ], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Column(x => x.Ts).DateTime64(6, \"UTC\").Table");
    }

    [Fact]
    public void Generate_SchemaBuilder_ColumnOverride_Nullable()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("count", new ChNullable(new ChInt32()))
            ], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Column(x => x.Count).Nullable().Table");
    }

    [Fact]
    public void Generate_SchemaBuilder_ColumnOverride_Decimal()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("amount", new ChDecimal(18, 4))
            ], new EngineSchema("MergeTree", OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Column(x => x.Amount).Decimal(18, 4).Table");
    }

    // --- New engine scaffold tests ---

    [Fact]
    public void Generate_SchemaBuilder_MemoryEngine()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("tmp", [
                new ColumnSchema("id", new ChUInt64())
            ], new EngineSchema("Memory", OrderBy: []))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Memory()");
        content.Should().NotContain(".OrderBy(");
    }

    [Fact]
    public void Generate_SchemaBuilder_LogEngine()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("logs", [
                new ColumnSchema("msg", new ChString())
            ], new EngineSchema("Log", OrderBy: []))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Log()");
    }

    [Fact]
    public void Generate_SchemaBuilder_NullEngine()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("blackhole", [
                new ColumnSchema("id", new ChUInt64())
            ], new EngineSchema("Null", OrderBy: []))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".Null()");
    }

    [Fact]
    public void Generate_SchemaBuilder_ReplicatedMergeTree()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64())
            ], new EngineSchema("ReplicatedMergeTree",
                EngineArgs: ["/clickhouse/tables/{shard}/{database}/{table}", "{replica}"],
                OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".ReplicatedMergeTree(");
        content.Should().NotContain(".Replicated(");
        content.Should().Contain("/clickhouse/tables/{shard}/{database}/{table}");
    }

    [Fact]
    public void Generate_SchemaBuilder_ReplicatedReplacingMergeTree()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("events", [
                new ColumnSchema("id", new ChUInt64()),
                new ColumnSchema("ver", new ChUInt64())
            ], new EngineSchema("ReplicatedReplacingMergeTree",
                EngineArgs: ["/zoo", "r1", "ver"],
                OrderBy: ["id"]))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        // Should emit as raw Engine() string since args include column references from introspection
        content.Should().Contain(".Engine(\"ReplicatedReplacingMergeTree(\\\"/zoo\\\", \\\"r1\\\", ver)\")");
        content.Should().NotContain(".Replicated(");
    }

    [Fact]
    public void Generate_SchemaBuilder_SetEngine()
    {
        var schema = new DatabaseSchema("test", [
            new TableSchema("ip_set", [
                new ColumnSchema("ip", new ChString())
            ], new EngineSchema("Set", OrderBy: []))
        ]);

        var result = _generator.Generate(schema, new ScaffoldOptions(GenerateSchemaBuilder: true));
        var content = GetBuilderContent(result);

        content.Should().Contain(".SetEngine()");
    }

    private static string GetBuilderContent(ScaffoldResult result) =>
        result.Files.First(f => f.FileName == "SchemaBuilderConfiguration.cs").Content;
}
