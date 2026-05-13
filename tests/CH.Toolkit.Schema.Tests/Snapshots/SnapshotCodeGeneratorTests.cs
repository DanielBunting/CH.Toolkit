using System.Reflection;
using CH.Toolkit.Schema.Snapshots;
using CH.Toolkit.Sql;
using CH.Toolkit.Types;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CH.Toolkit.Schema.Tests.Snapshots;

/// <summary>
/// End-to-end round-trip tests: build a DatabaseSchema, emit a snapshot file, compile it
/// in-memory with Roslyn, load the resulting assembly, instantiate the snapshot class,
/// and assert the reconstructed DatabaseSchema equals the original.
/// </summary>
public class SnapshotCodeGeneratorTests
{
    private readonly SnapshotCodeGenerator _generator = new();

    [Fact]
    public void Roundtrip_MinimalSingleTable_Equals()
    {
        var original = new DatabaseSchema(
            "minimal",
            [
                new TableSchema(
                    Name: "events",
                    Columns: [new ColumnSchema("id", new ChUInt64())],
                    Engine: new EngineSchema("MergeTree", OrderBy: ["id"]))
            ]);

        var rebuilt = RoundtripThroughSnapshot(original, "20240101000000");

        rebuilt.Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Roundtrip_TableWithEveryColumnFeature_Equals()
    {
        var original = new DatabaseSchema(
            "feature_rich",
            [
                new TableSchema(
                    Name: "events",
                    Columns:
                    [
                        new ColumnSchema("id", new ChUuid()),
                        new ColumnSchema("ts", new ChDateTime64(3, "UTC")),
                        new ColumnSchema(
                            "country",
                            new ChLowCardinality(new ChString()),
                            Comment: "ISO 3166-1 alpha-2"),
                        new ColumnSchema(
                            "revenue",
                            new ChDecimal(18, 6),
                            Codec: "ZSTD(3)"),
                        new ColumnSchema(
                            "event_date",
                            new ChDate(),
                            Default: new ColumnDefault(ColumnDefaultKind.Default, "toDate(ts)")),
                        new ColumnSchema(
                            "expires",
                            new ChDateTime(),
                            TtlExpression: "ts + INTERVAL 90 DAY"),
                        new ColumnSchema(
                            "tags",
                            new ChArray(new ChString())),
                        new ColumnSchema(
                            "props",
                            new ChMap(new ChString(), new ChString())),
                        new ColumnSchema(
                            "status",
                            new ChEnum8([("active", 1), ("inactive", 2)])),
                    ],
                    Engine: new EngineSchema(
                        EngineName: "MergeTree",
                        OrderBy: ["ts", "id"],
                        PartitionBy: ["toYYYYMM(ts)"],
                        Settings: new Dictionary<string, string> { ["index_granularity"] = "8192" }),
                    Indexes: [new SkippingIndexDef("idx_country", "country", "bloom_filter(0.01)", 4)],
                    Projections: [new ProjectionDef("proj_by_status", "SELECT * ORDER BY status, ts")],
                    Comment: "fully featured")
            ]);

        var rebuilt = RoundtripThroughSnapshot(original, "20240202000000");

        rebuilt.Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Roundtrip_MultipleTables_Equals()
    {
        var original = new DatabaseSchema(
            "multi",
            [
                MakeMinimalTable("a"),
                MakeMinimalTable("b"),
                MakeMinimalTable("c"),
            ]);

        var rebuilt = RoundtripThroughSnapshot(original, "20240303000000");

        rebuilt.Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Roundtrip_WithMaterializedView_Equals()
    {
        var original = new DatabaseSchema(
            "with_mv",
            [MakeMinimalTable("source")],
            MaterializedViews:
            [
                new MaterializedViewSchema(
                    Name: "mv_daily",
                    SelectQuery: "SELECT toDate(ts) AS d, count() FROM source GROUP BY d",
                    Engine: new EngineSchema("AggregatingMergeTree", OrderBy: ["d"]),
                    Comment: "daily rollup")
            ]);

        var rebuilt = RoundtripThroughSnapshot(original, "20240404000000");

        rebuilt.Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Roundtrip_WithDictionary_Equals()
    {
        var original = new DatabaseSchema(
            "with_dict",
            [MakeMinimalTable("t")],
            Dictionaries:
            [
                new DictionarySchema(
                    Name: "country_names",
                    PrimaryKeys: ["country_code"],
                    Attributes:
                    [
                        new DictionaryAttribute("country_name", new ChString()),
                        new DictionaryAttribute("population", new ChUInt64(), DefaultExpression: "0"),
                    ],
                    Source: new DictionarySourceConfig(
                        "ClickHouse",
                        new Dictionary<string, string>
                        {
                            ["host"] = "localhost",
                            ["port"] = "9000",
                            ["db"] = "with_dict",
                            ["table"] = "countries_source",
                        }),
                    Layout: new DictionaryLayout("Cache", new Dictionary<string, string> { ["size_in_cells"] = "50000" }),
                    Lifetime: new DictionaryLifetime(60, 300),
                    Comment: "country lookup")
            ]);

        var rebuilt = RoundtripThroughSnapshot(original, "20240505000000");

        rebuilt.Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Roundtrip_StringWithSpecialCharacters_PreservesContent()
    {
        var original = new DatabaseSchema(
            "escapes",
            [
                new TableSchema(
                    Name: "evil",
                    Columns:
                    [
                        new ColumnSchema(
                            "id",
                            new ChUInt64(),
                            Comment: "has \"quotes\" and \\ backslash and \n newline")
                    ],
                    Engine: new EngineSchema("MergeTree", OrderBy: ["id"]),
                    Comment: "comment with \"escaped\" chars")
            ]);

        var rebuilt = RoundtripThroughSnapshot(original, "20240606000000");

        rebuilt.Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Generate_EmitsAutoGeneratedHeader()
    {
        var schema = new DatabaseSchema("h", [MakeMinimalTable("t")]);

        var file = _generator.Generate(schema, "20240101000000");

        file.Content.Should().StartWith("// <auto-generated />");
        file.Content.Should().Contain("public sealed class Snapshot_20240101000000_h : SchemaSnapshot");
    }

    [Fact]
    public void Generate_SanitisesDatabaseNameInClassName()
    {
        var schema = new DatabaseSchema("my-db.test", [MakeMinimalTable("t")]);

        var file = _generator.Generate(schema, "20240101000000");

        file.Content.Should().Contain("Snapshot_20240101000000_my_db_test");
    }

    // ─────────────────────── Phase 6 gap-fill: expanded round-trip coverage ───────────────────────

    [Fact]
    public void Roundtrip_EngineWithArgsAndSampleBy_Equals()
    {
        var original = new DatabaseSchema(
            "engine_args",
            [
                new TableSchema(
                    Name: "events",
                    Columns:
                    [
                        new ColumnSchema("id", new ChUInt64()),
                        new ColumnSchema("ver", new ChUInt64()),
                    ],
                    Engine: new EngineSchema(
                        "ReplacingMergeTree",
                        EngineArgs: ["ver"],
                        OrderBy: ["id"],
                        SampleBy: "id"))
            ]);

        RoundtripThroughSnapshot(original, "20240707000000").Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Roundtrip_OnClusterOnEverything_Equals()
    {
        var original = new DatabaseSchema(
            "cluster_db",
            [
                new TableSchema(
                    Name: "events",
                    Columns: [new ColumnSchema("id", new ChUInt64())],
                    Engine: new EngineSchema("MergeTree", OrderBy: ["id"]),
                    OnCluster: "main_cluster")
            ],
            MaterializedViews:
            [
                new MaterializedViewSchema(
                    Name: "mv_rollup",
                    SelectQuery: "SELECT count() FROM events",
                    Engine: new EngineSchema("MergeTree", OrderBy: ["count()"]),
                    OnCluster: "main_cluster")
            ]);

        RoundtripThroughSnapshot(original, "20240808000000").Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Roundtrip_MultipleIndexesAndProjections_Equals()
    {
        var original = new DatabaseSchema(
            "many_idx",
            [
                new TableSchema(
                    Name: "events",
                    Columns:
                    [
                        new ColumnSchema("id", new ChUInt64()),
                        new ColumnSchema("country", new ChString()),
                        new ColumnSchema("status", new ChString()),
                        new ColumnSchema("ts", new ChDateTime()),
                    ],
                    Engine: new EngineSchema("MergeTree", OrderBy: ["id"]),
                    Indexes:
                    [
                        new SkippingIndexDef("idx_country", "country", "bloom_filter(0.01)", 4),
                        new SkippingIndexDef("idx_status", "status", "set(50)", 1),
                        new SkippingIndexDef("idx_ts", "ts", "minmax", 1),
                    ],
                    Projections:
                    [
                        new ProjectionDef("p_by_country", "SELECT country, count() GROUP BY country"),
                        new ProjectionDef("p_by_status", "SELECT status, count() GROUP BY status"),
                    ])
            ]);

        RoundtripThroughSnapshot(original, "20240909000000").Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Roundtrip_MultipleMaterializedViews_Equals()
    {
        var original = new DatabaseSchema(
            "many_mv",
            [MakeMinimalTable("source")],
            MaterializedViews:
            [
                new MaterializedViewSchema(
                    Name: "mv_daily",
                    SelectQuery: "SELECT toDate(ts) AS d, count() FROM source GROUP BY d",
                    Engine: new EngineSchema("AggregatingMergeTree", OrderBy: ["d"])),
                new MaterializedViewSchema(
                    Name: "mv_hourly",
                    SelectQuery: "SELECT toStartOfHour(ts) AS h, count() FROM source GROUP BY h",
                    Engine: new EngineSchema("AggregatingMergeTree", OrderBy: ["h"])),
                new MaterializedViewSchema(
                    Name: "mv_country",
                    SelectQuery: "SELECT country, count() FROM source GROUP BY country",
                    Engine: new EngineSchema("AggregatingMergeTree", OrderBy: ["country"])),
            ]);

        RoundtripThroughSnapshot(original, "20241010000000").Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Roundtrip_MultipleDictionaries_Equals()
    {
        var src = new DictionarySourceConfig(
            "ClickHouse",
            new Dictionary<string, string> { ["host"] = "localhost", ["db"] = "many_dict" });
        var layout = new DictionaryLayout("Flat", null);
        var lifetime = new DictionaryLifetime(0, 300);

        var original = new DatabaseSchema(
            "many_dict",
            [MakeMinimalTable("t")],
            Dictionaries:
            [
                new DictionarySchema(
                    Name: "countries",
                    PrimaryKeys: ["code"],
                    Attributes: [new DictionaryAttribute("name", new ChString())],
                    Source: src, Layout: layout, Lifetime: lifetime),
                new DictionarySchema(
                    Name: "regions",
                    PrimaryKeys: ["code"],
                    Attributes: [new DictionaryAttribute("name", new ChString())],
                    Source: src, Layout: layout, Lifetime: lifetime),
                new DictionarySchema(
                    Name: "currencies",
                    PrimaryKeys: ["code"],
                    Attributes: [new DictionaryAttribute("name", new ChString())],
                    Source: src, Layout: layout, Lifetime: lifetime),
            ]);

        RoundtripThroughSnapshot(original, "20241111000000").Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Roundtrip_ColumnDefaultVariants_Materialized_Alias_Ephemeral_AndColumnTtl_Equals()
    {
        var original = new DatabaseSchema(
            "defaults",
            [
                new TableSchema(
                    Name: "events",
                    Columns:
                    [
                        new ColumnSchema("id", new ChUInt64()),
                        new ColumnSchema(
                            "computed",
                            new ChUInt64(),
                            Default: new ColumnDefault(ColumnDefaultKind.Materialized, "id * 2")),
                        new ColumnSchema(
                            "alias_col",
                            new ChUInt64(),
                            Default: new ColumnDefault(ColumnDefaultKind.Alias, "id")),
                        new ColumnSchema(
                            "ephemeral_col",
                            new ChString(),
                            Default: new ColumnDefault(ColumnDefaultKind.Ephemeral, "'placeholder'")),
                        new ColumnSchema(
                            "expires",
                            new ChDateTime(),
                            TtlExpression: "expires + INTERVAL 30 DAY"),
                    ],
                    Engine: new EngineSchema("MergeTree", OrderBy: ["id"]))
            ]);

        RoundtripThroughSnapshot(original, "20241212000000").Should().BeEquivalentTo(original);
    }

    private static TableSchema MakeMinimalTable(string name) =>
        new(
            Name: name,
            Columns: [new ColumnSchema("id", new ChUInt64())],
            Engine: new EngineSchema("MergeTree", OrderBy: ["id"]));

    /// <summary>
    /// Generates a snapshot file from <paramref name="schema"/>, compiles it with Roslyn,
    /// loads the assembly, instantiates the resulting snapshot class, and returns its schema.
    /// </summary>
    private DatabaseSchema RoundtripThroughSnapshot(DatabaseSchema schema, string migrationId)
    {
        var file = _generator.Generate(schema, migrationId);

        var syntaxTree = CSharpSyntaxTree.ParseText(file.Content);
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .Cast<MetadataReference>()
            .ToList();

        var compilation = CSharpCompilation.Create(
            assemblyName: "RoundtripSnapshot_" + Guid.NewGuid().ToString("N"),
            syntaxTrees: [syntaxTree],
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var ms = new MemoryStream();
        var emitResult = compilation.Emit(ms);
        if (!emitResult.Success)
        {
            var errors = string.Join(
                Environment.NewLine,
                emitResult.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()));
            throw new InvalidOperationException(
                $"Roslyn compilation of generated snapshot failed:{Environment.NewLine}{errors}{Environment.NewLine}{Environment.NewLine}--- Generated source ---{Environment.NewLine}{file.Content}");
        }

        ms.Position = 0;
        var assembly = Assembly.Load(ms.ToArray());
        var snapshotType = assembly.GetTypes()
            .Single(t => t.IsSubclassOf(typeof(SchemaSnapshot)) && !t.IsAbstract);
        var snapshot = (SchemaSnapshot)Activator.CreateInstance(snapshotType)!;

        snapshot.MigrationId.Should().Be(migrationId);
        snapshot.DatabaseName.Should().Be(schema.Name);

        return snapshot.GetSchema();
    }
}
