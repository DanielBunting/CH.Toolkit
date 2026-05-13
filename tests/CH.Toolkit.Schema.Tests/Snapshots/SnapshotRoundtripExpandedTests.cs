using System.Reflection;
using CH.Toolkit.Schema.Snapshots;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CH.Toolkit.Schema.Tests.Snapshots;

/// <summary>
/// Verifies that a DatabaseSchema with diverse content survives the full SnapshotCodeGenerator
/// pipeline — emit → Roslyn-compile → load → instantiate → BuildSchema — and produces an
/// equivalent schema. This is the most rigorous round-trip we can run in-process.
/// </summary>
public class SnapshotRoundtripExpandedTests
{
    [Fact]
    public void Schema_WithEveryFeature_RoundTripThroughRoslyn_ProducesEqualSchema()
    {
        var original = new DatabaseSchema(
            "expanded_db",
            [
                new TableSchema(
                    Name: "events",
                    Columns:
                    [
                        new ColumnSchema("id", new CH.Toolkit.Types.ChUInt64()),
                        new ColumnSchema("country", new CH.Toolkit.Types.ChLowCardinality(new CH.Toolkit.Types.ChString())),
                        new ColumnSchema("ts", new CH.Toolkit.Types.ChDateTime64(3, "UTC")),
                        new ColumnSchema("tags", new CH.Toolkit.Types.ChArray(new CH.Toolkit.Types.ChString())),
                    ],
                    Engine: new EngineSchema(
                        "ReplacingMergeTree",
                        EngineArgs: ["ts"],
                        OrderBy: ["id"],
                        PartitionBy: ["toYYYYMM(ts)"],
                        SampleBy: "id"),
                    Indexes: [new CH.Toolkit.Sql.SkippingIndexDef("idx_country", "country", "bloom_filter(0.01)", 4)],
                    Projections: [new CH.Toolkit.Sql.ProjectionDef("p_country", "SELECT * ORDER BY country")])
            ],
            MaterializedViews:
            [
                new MaterializedViewSchema(
                    Name: "mv_daily",
                    SelectQuery: "SELECT toDate(ts) AS d, count() FROM events GROUP BY d",
                    Engine: new EngineSchema("AggregatingMergeTree", OrderBy: ["d"]))
            ],
            Dictionaries:
            [
                new DictionarySchema(
                    Name: "country_lookup",
                    PrimaryKeys: ["code"],
                    Attributes: [new DictionaryAttribute("name", new CH.Toolkit.Types.ChString())],
                    Source: new DictionarySourceConfig(
                        "ClickHouse",
                        new Dictionary<string, string> { ["host"] = "localhost", ["db"] = "expanded_db" }),
                    Layout: new DictionaryLayout("Flat", null),
                    Lifetime: new DictionaryLifetime(0, 300))
            ]);

        var generator = new SnapshotCodeGenerator();
        var file = generator.Generate(original, "20260101000000");

        var syntaxTree = CSharpSyntaxTree.ParseText(file.Content);
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .Cast<MetadataReference>()
            .ToList();

        var compilation = CSharpCompilation.Create(
            assemblyName: "ExpandedRoundtrip_" + Guid.NewGuid().ToString("N"),
            syntaxTrees: [syntaxTree],
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        if (!emit.Success)
        {
            var errors = string.Join(Environment.NewLine,
                emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
            throw new InvalidOperationException($"Roslyn compile failed:{Environment.NewLine}{errors}");
        }

        ms.Position = 0;
        var assembly = Assembly.Load(ms.ToArray());
        var snapshotType = assembly.GetTypes()
            .Single(t => t.IsSubclassOf(typeof(SchemaSnapshot)) && !t.IsAbstract);
        var snapshot = (SchemaSnapshot)Activator.CreateInstance(snapshotType)!;

        snapshot.MigrationId.Should().Be("20260101000000");
        snapshot.DatabaseName.Should().Be("expanded_db");
        snapshot.GetSchema().Should().BeEquivalentTo(original);
    }
}
