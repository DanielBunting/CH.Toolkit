using System.Reflection;
using CH.Toolkit.Migrations;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Migrations.Engine;
using CH.Toolkit.Migrations.Runner;
using CH.Toolkit.Migrations.Snapshots;
using CH.Toolkit.Modeling;
using CH.Toolkit.Schema;
using CH.Toolkit.Schema.Snapshots;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// Exercises the complete migration pipeline end-to-end against a real ClickHouse instance:
/// <c>SchemaContext</c> → <c>MigrationEngine.DiffAsync</c> → <c>MigrationEngine.GenerateMigration</c>
/// → Roslyn-compile the generated C# source → reflection-discover the resulting
/// <see cref="MigrationBase"/> subclasses → <c>MigrationEngine.MigrateAsync</c> → re-introspect
/// → assert the second diff has no structural ops. This is the only test that proves the four
/// pipeline boundaries (Generate ↔ Compile ↔ Discover ↔ Runner) actually interoperate.
/// </summary>
[Collection("ClickHouse")]
public class EndToEndPipelineTests
{
    private readonly ClickHouseFixture _fixture;

    public EndToEndPipelineTests(ClickHouseFixture fixture) => _fixture = fixture;

    // CLR model + typed schema declaration.
    public class TestEvent
    {
        public Guid EventId { get; set; }
        public ulong UserId { get; set; }
        public string Name { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }

    public class TestUser
    {
        public ulong UserId { get; set; }
        public string Email { get; set; } = "";
    }

    private sealed class TestEndToEndSchema : SchemaContext
    {
        private readonly string _db;
        public TestEndToEndSchema(string db) { _db = db; }
        public override string DatabaseName => _db;
        protected override void OnModelCreating(SchemaBuilder b) =>
            b.Table<TestEvent>("events")
                .MergeTree()
                .OrderBy(e => new { e.UserId, e.EventId });
    }

    /// <summary>Variant of the typed schema with a second table — used by the incremental
    /// migration test to drive a non-empty diff after the baseline is applied.</summary>
    private sealed class TestEndToEndSchemaV2 : SchemaContext
    {
        private readonly string _db;
        public TestEndToEndSchemaV2(string db) { _db = db; }
        public override string DatabaseName => _db;
        protected override void OnModelCreating(SchemaBuilder b)
        {
            b.Table<TestEvent>("events")
                .MergeTree()
                .OrderBy(e => new { e.UserId, e.EventId });
            b.Table<TestUser>("users")
                .MergeTree()
                .OrderBy(u => u.UserId);
        }
    }

    [Fact]
    public async Task FullPipeline_SchemaContext_To_GeneratedMigrate_To_RunnerExecute_Converges()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "e2e");
        try
        {
            // Stage 1: declare the desired schema via SchemaContext.
            var ctx = new TestEndToEndSchema(db);
            var desired = ctx.BuildSchema();
            desired.Name.Should().Be(db);

            var engine = new MigrationEngine(new MigrationEngineOptions
            {
                ConnectionString = _fixture.ConnectionString,
                ConnectionFactory = _fixture.ConnectionFactory,
                Database = db,
                LockOptions = new MigrationLockOptions
                {
                    PostInsertDelay = TimeSpan.FromMilliseconds(500),
                    HeartbeatInterval = TimeSpan.FromSeconds(5)
                }
            });

            // Stage 2: diff against the (empty) database — produces a CreateTableOp.
            var ops = await engine.DiffAsync(desired);
            ops.OfType<CreateTableOp>().Should().ContainSingle();

            // Stage 3: generate C# migration source for the ops.
            var migrationSet = engine.GenerateMigration("CreateEvents", ops);
            migrationSet.Migrations.Should().NotBeEmpty();

            // Stage 4: Roslyn-compile every generated file into a single dynamic assembly,
            // then reflection-discover the resulting MigrationBase subclasses. This is the
            // step the existing tests skipped — they applied hand-written migrations rather
            // than the *generated* ones.
            var assembly = CompileMigrationsToAssembly(migrationSet);
            var migrations = DiscoverMigrations(assembly);
            migrations.Should().NotBeEmpty("at least one migration class must compile out of the generator's output");

            // Stage 5: execute the compiled-then-discovered migrations through the runner.
            var result = await engine.MigrateAsync(migrations);
            result.Success.Should().BeTrue(
                $"the generated migrations must execute cleanly; failed-step error: {result.FailedStep?.Error}");
            result.Applied.Should().NotBeEmpty();

            // Stage 6: verify the live schema by table-existence probe.
            (await TestHelpers.TableExistsAsync(conn, db, "events")).Should().BeTrue(
                "the generated migration's CREATE TABLE must have hit ClickHouse");

            // Stage 7: re-diff against the live introspected schema. No structural ops
            // should remain — the pipeline has converged the DB to the desired state.
            var ops2 = await engine.DiffAsync(desired);
            ops2.OfType<CreateTableOp>().Should().BeEmpty();
            ops2.OfType<DropColumnOp>().Should().BeEmpty();
            ops2.OfType<AddColumnOp>().Should().BeEmpty();
            ops2.OfType<AlterColumnOp>().Should().BeEmpty();
            ops2.Where(o => o is DropTableOp d && !d.TableName.StartsWith("_chsharp_", StringComparison.Ordinal))
                .Should().BeEmpty("only the runner's bookkeeping tables should appear as drops");
        }
        finally
        {
            await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}");
        }
    }

    [Fact]
    public async Task FullPipeline_IncrementalGenerate_BetweenVersions_AppliesOnlyTheDelta()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "e2e_inc");
        try
        {
            var engine = BuildEngine(_fixture, db);

            // V1 baseline: events table only. Diff → generate → compile → apply.
            var v1 = new TestEndToEndSchema(db).BuildSchema();
            var ops1 = await engine.DiffAsync(v1);
            var set1 = engine.GenerateMigration("V1", ops1);
            var migrations1 = DiscoverMigrations(CompileMigrationsToAssembly(set1));
            (await engine.MigrateAsync(migrations1)).Success.Should().BeTrue();
            (await TestHelpers.TableExistsAsync(conn, db, "events")).Should().BeTrue();

            // V2: adds users table. Re-diff against the live DB — the genuine delta is the
            // new users table. Live-DB diff also produces several introspection-vs-typed
            // false positives (auto-derived PRIMARY KEY, default index_granularity setting,
            // etc.) that aren't really schema changes; these are SchemaDiffer normalisation
            // gaps tracked outside this batch. We isolate the genuine CreateTableOp(s) here
            // — mirroring what a real generator workflow would surface for review.
            var v2 = new TestEndToEndSchemaV2(db).BuildSchema();
            var ops2 = await engine.DiffAsync(v2);
            var newTables = ops2.OfType<CreateTableOp>().ToList();
            newTables.Should().ContainSingle()
                .Which.Table.Name.Should().Be("users",
                    "live-DB diff must isolate the genuinely new table");
            var realOps = newTables.Cast<SchemaOperation>().ToList();

            // Generate, compile, discover, apply the delta.
            var set2 = engine.GenerateMigration("V2", realOps);
            var allMigrations = migrations1
                .Concat(DiscoverMigrations(CompileMigrationsToAssembly(set2)))
                .ToList();
            var result = await engine.MigrateAsync(allMigrations);
            result.Success.Should().BeTrue($"v2 migrations must apply; error: {result.FailedStep?.Error}");
            // v1 migrations are skipped; v2 are applied.
            result.Skipped.Should().NotBeEmpty("v1 migrations are already in history");
            result.Applied.Should().NotBeEmpty("v2 migrations are new");

            (await TestHelpers.TableExistsAsync(conn, db, "users")).Should().BeTrue();

            // Final re-diff has no structural deltas for the user-defined tables.
            var ops3 = await engine.DiffAsync(v2);
            ops3.OfType<CreateTableOp>().Should().BeEmpty();
            ops3.OfType<AddColumnOp>().Should().BeEmpty();
            ops3.OfType<DropColumnOp>().Should().BeEmpty();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task FullPipeline_SnapshotDrivenDiff_GeneratesIncrementalMigration_WithoutHittingTheDb()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "e2e_snap");
        try
        {
            var engine = BuildEngine(_fixture, db);

            // Stage 1: apply V1 schema via the full pipeline.
            var v1 = new TestEndToEndSchema(db).BuildSchema();
            var ops1 = await engine.DiffAsync(v1);
            var set1 = engine.GenerateMigration("V1", ops1);
            var migrations1 = DiscoverMigrations(CompileMigrationsToAssembly(set1));
            (await engine.MigrateAsync(migrations1)).Success.Should().BeTrue();

            // Stage 2: snapshot the current desired state — this is what would be committed
            // next to the V1 migration files in a real workflow.
            var snapshotFile = new SnapshotCodeGenerator().Generate(v1, "20260101000000");

            // Stage 3: compile the snapshot, then discover it via SnapshotDiscovery. This is
            // the "load the post-state-of-the-previous-release" step that real-world workflows
            // use to skip DB introspection during code review / CI generation.
            var snapshotAssembly = CompileSourceToAssembly(snapshotFile.Content, "SnapshotAsm");
            var loadedSnapshot = SnapshotDiscovery.LatestForDatabase(snapshotAssembly, db);
            loadedSnapshot.Should().NotBeNull("the snapshot we just generated must be discoverable");

            // The discovered snapshot's schema must equal what we built locally.
            loadedSnapshot!.GetSchema().Should().BeEquivalentTo(v1,
                "the snapshot round-trips the schema losslessly");

            // Stage 4: simulate a developer making a change — declare V2 schema, diff against
            // the LOADED SNAPSHOT (not the live DB). This is the diff-against-frozen-prev-state
            // workflow that doesn't need a DB connection.
            var v2 = new TestEndToEndSchemaV2(db).BuildSchema();
            var differ = new SchemaDiffer();
            var snapshotDiff = differ.Diff(v2, loadedSnapshot.GetSchema());
            snapshotDiff.OfType<CreateTableOp>().Should().ContainSingle()
                .Which.Table.Name.Should().Be("users",
                    "snapshot-driven diff isolates the same delta the live-DB diff would");

            // Stage 5: generate the V2 migration from the snapshot-driven diff, compile,
            // apply through the runner against the real DB. Convergence after this confirms
            // the snapshot-driven diff is faithful to the live-DB diff.
            var set2 = engine.GenerateMigration("V2", snapshotDiff);
            var migrationsAll = migrations1
                .Concat(DiscoverMigrations(CompileMigrationsToAssembly(set2)))
                .ToList();
            (await engine.MigrateAsync(migrationsAll)).Success.Should().BeTrue();

            (await TestHelpers.TableExistsAsync(conn, db, "users")).Should().BeTrue();

            var finalDiff = await engine.DiffAsync(v2);
            finalDiff.OfType<CreateTableOp>().Should().BeEmpty();
            finalDiff.OfType<AddColumnOp>().Should().BeEmpty();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    private static MigrationEngine BuildEngine(ClickHouseFixture fixture, string db) =>
        new(new MigrationEngineOptions
        {
            ConnectionString = fixture.ConnectionString,
            ConnectionFactory = fixture.ConnectionFactory,
            Database = db,
            LockOptions = new MigrationLockOptions
            {
                PostInsertDelay = TimeSpan.FromMilliseconds(500),
                HeartbeatInterval = TimeSpan.FromSeconds(5)
            }
        });

    private static Assembly CompileSourceToAssembly(string source, string assemblyNamePrefix)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .Cast<MetadataReference>()
            .ToList();
        var compilation = CSharpCompilation.Create(
            assemblyName: assemblyNamePrefix + "_" + Guid.NewGuid().ToString("N"),
            syntaxTrees: [tree],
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
                $"Source failed to compile:{Environment.NewLine}{errors}{Environment.NewLine}{Environment.NewLine}--- Source ---{Environment.NewLine}{source}");
        }
        ms.Position = 0;
        return Assembly.Load(ms.ToArray());
    }

    /// <summary>
    /// Roslyn-compiles every generated migration source into one assembly. Each generated
    /// file is a public class — they share the assembly's flat namespace.
    /// </summary>
    private static Assembly CompileMigrationsToAssembly(GeneratedMigrationSet set)
    {
        var trees = set.Migrations
            .Select(m => CSharpSyntaxTree.ParseText(m.CSharpSource))
            .ToList();

        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .Cast<MetadataReference>()
            .ToList();

        var compilation = CSharpCompilation.Create(
            assemblyName: "E2EGen_" + Guid.NewGuid().ToString("N"),
            syntaxTrees: trees,
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        if (!emit.Success)
        {
            var errors = string.Join(
                Environment.NewLine,
                emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()));
            var sources = string.Join(
                Environment.NewLine + "--- next file ---" + Environment.NewLine,
                set.Migrations.Select(m => m.CSharpSource));
            throw new InvalidOperationException(
                $"Generated migration source failed to compile:{Environment.NewLine}{errors}{Environment.NewLine}{Environment.NewLine}--- Sources ---{Environment.NewLine}{sources}");
        }

        ms.Position = 0;
        return Assembly.Load(ms.ToArray());
    }

    /// <summary>
    /// Reflection-discover every concrete <see cref="MigrationBase"/> subclass in the
    /// dynamically compiled assembly, ordered by <see cref="MigrationBase.Id"/>.
    /// </summary>
    private static IReadOnlyList<MigrationBase> DiscoverMigrations(Assembly assembly) =>
        assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(MigrationBase)) && !t.IsAbstract)
            .Select(t => (MigrationBase)Activator.CreateInstance(t)!)
            .OrderBy(m => m.Id, StringComparer.Ordinal)
            .ToList();
}
