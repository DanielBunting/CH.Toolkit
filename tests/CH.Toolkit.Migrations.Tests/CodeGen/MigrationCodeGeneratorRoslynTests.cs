using System.Reflection;
using CH.Toolkit.Migrations.CodeGen;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using CH.Toolkit.Types;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CH.Toolkit.Migrations.Tests.CodeGen;

/// <summary>
/// Roslyn-compile coverage for <see cref="MigrationCodeGenerator"/>. The existing 31 tests in
/// <see cref="MigrationCodeGeneratorTests"/> string-match the generated output; these tests
/// close the loop by compiling, instantiating, invoking <see cref="MigrationBase.Migrate"/>,
/// and asserting the body is non-empty for every diff-emittable op kind. The reflection
/// sentinel ensures any newly-added <see cref="SchemaOperation"/> subclass also gets a
/// corresponding test row — preventing the silent-skip bug Phase F surfaced from recurring.
/// </summary>
public class MigrationCodeGeneratorRoslynTests
{
    private static readonly TableSchema MinimalTable = new(
        "events",
        [new ColumnSchema("id", new ChUInt64())],
        new EngineSchema("MergeTree", OrderBy: ["id"]));

    private static readonly MaterializedViewSchema MinimalMv = new(
        Name: "mv",
        SelectQuery: "SELECT count() FROM events",
        Engine: new EngineSchema("AggregatingMergeTree", OrderBy: ["count()"]));

    private static readonly DictionarySchema MinimalDict = new(
        Name: "dict",
        PrimaryKeys: ["code"],
        Attributes: [new DictionaryAttribute("name", new ChString())],
        Source: new DictionarySourceConfig(
            "ClickHouse",
            new Dictionary<string, string> { ["host"] = "localhost", ["db"] = "test" }),
        Layout: new DictionaryLayout("Flat", null),
        Lifetime: new DictionaryLifetime(0, 300));

    public static IEnumerable<object[]> EveryOpType()
    {
        // One row per concrete SchemaOperation subclass. The second column is the op kind
        // we expect to see on the OTHER side of round-tripping through Migrate(): in most
        // cases that's the same type as the input.
        yield return [new CreateTableOp(MinimalTable), typeof(CreateTableOp)];
        yield return [new DropTableOp("events"), typeof(DropTableOp)];
        yield return [new AddColumnOp("events", new ColumnSchema("country", new ChString())), typeof(AddColumnOp)];
        yield return [new DropColumnOp("events", "country"), typeof(DropColumnOp)];
        yield return [new AlterColumnOp("events",
            new ColumnSchema("id", new ChUInt64()),
            new ColumnSchema("id", new ChUInt32())), typeof(AlterColumnOp)];
        yield return [new RenameColumnOp("events", "old", "new_"), typeof(RenameColumnOp)];
        yield return [new AddIndexOp("events", new SkippingIndexDef("idx", "country", "set(100)", 1)), typeof(AddIndexOp)];
        yield return [new DropIndexOp("events", "idx"), typeof(DropIndexOp)];
        yield return [new AddProjectionOp("events", new ProjectionDef("p", "SELECT id ORDER BY id")), typeof(AddProjectionOp)];
        yield return [new DropProjectionOp("events", "p"), typeof(DropProjectionOp)];
        yield return [new ModifyOrderByOp("events", ["id", "country"]), typeof(ModifyOrderByOp)];
        yield return [new ModifyTtlOp("events", [new TtlClause("created_at + INTERVAL 30 DAY")]), typeof(ModifyTtlOp)];
        yield return [new ModifySettingOp("events", "merge_with_ttl_timeout", "86400"), typeof(ModifySettingOp)];
        yield return [new ResetSettingOp("events", "merge_with_ttl_timeout"), typeof(ResetSettingOp)];
        yield return [new ModifyTableCommentOp("events", "primary event store"), typeof(ModifyTableCommentOp)];
        yield return [new ModifyColumnCommentOp("events", "id", "primary key"), typeof(ModifyColumnCommentOp)];
        yield return [new CreateMaterializedViewOp(MinimalMv), typeof(CreateMaterializedViewOp)];
        yield return [new DropMaterializedViewOp("mv"), typeof(DropMaterializedViewOp)];
        yield return [new AlterMaterializedViewOp("mv", MinimalMv, MinimalMv), typeof(AlterMaterializedViewOp)];
        yield return [new CreateDictionaryOp(MinimalDict), typeof(CreateDictionaryOp)];
        yield return [new DropDictionaryOp("dict"), typeof(DropDictionaryOp)];
        yield return [new UnsupportedEngineChangeOp("events", "engine", "MergeTree", "ReplacingMergeTree"), typeof(UnsupportedEngineChangeOp)];
        yield return [new RawSqlOp("SELECT 1"), typeof(RawSqlOp)];
    }

    [Theory]
    [MemberData(nameof(EveryOpType))]
    public void GenerateCSharp_OpType_RoslynCompilesAndProducesNonEmptyMigrateBody(
        SchemaOperation op, Type expectedOutputOpType)
    {
        var source = new MigrationCodeGenerator().GenerateCSharp("T", "20260101000000", [op]);
        var migration = CompileAndInstantiate(source);

        migration.Id.Should().Be("20260101000000");
        migration.Name.Should().Be("T");

        var builder = new MigrationBuilder();
        migration.Migrate(builder);
        builder.Operations.Should().NotBeEmpty(
            "every diff-emittable op type must produce a non-empty Migrate body");
        builder.Operations[0].Should().BeOfType(expectedOutputOpType,
            "the generator should round-trip the input op type without lossy translation");
    }

    [Fact]
    public void EveryConcreteSchemaOperation_IsRepresentedInGeneratorCoverage()
    {
        // Reflection sentinel: any new SchemaOperation subclass automatically becomes a
        // covered op only if it's added to EveryOpType(). Failing here means someone added
        // an op but forgot the corresponding test row — most likely also forgot the
        // GenerateMigrateBody switch case.
        var concrete = typeof(SchemaOperation).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(SchemaOperation)) && !t.IsAbstract)
            .Select(t => t.Name)
            .ToHashSet();
        var covered = EveryOpType()
            .Select(row => ((SchemaOperation)row[0]).GetType().Name)
            .ToHashSet();
        concrete.Should().BeSubsetOf(covered,
            "every concrete SchemaOperation subclass must have a row in EveryOpType()");
    }

    [Fact]
    public void GenerateCSharp_EveryOpType_InOneMigration_RoslynCompiles()
    {
        // Smoke test: generator handles a realistic mix of ops in a single migration body.
        var ops = EveryOpType().Select(row => (SchemaOperation)row[0]).ToArray();
        var source = new MigrationCodeGenerator().GenerateCSharp("Mix", "20260101000000", ops);

        var migration = CompileAndInstantiate(source);
        var builder = new MigrationBuilder();
        migration.Migrate(builder);
        builder.Operations.Should().HaveCount(ops.Length,
            "each input op should contribute exactly one Migrate-body operation");
    }

    private static MigrationBase CompileAndInstantiate(string source)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source);
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .Cast<MetadataReference>()
            .ToList();

        var compilation = CSharpCompilation.Create(
            assemblyName: "MigGen_" + Guid.NewGuid().ToString("N"),
            syntaxTrees: [syntaxTree],
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        if (!emit.Success)
        {
            var errors = string.Join(
                Environment.NewLine,
                emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()));
            throw new InvalidOperationException(
                $"Generated source failed to compile:{Environment.NewLine}{errors}{Environment.NewLine}{Environment.NewLine}--- Source ---{Environment.NewLine}{source}");
        }

        ms.Position = 0;
        var assembly = Assembly.Load(ms.ToArray());
        var migrationType = assembly.GetTypes()
            .Single(t => t.IsSubclassOf(typeof(MigrationBase)) && !t.IsAbstract);
        return (MigrationBase)Activator.CreateInstance(migrationType)!;
    }
}
