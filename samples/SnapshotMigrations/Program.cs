using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Schema;
using CH.Toolkit.Schema.CodeGen;
using CH.Toolkit.Schema.Snapshots;
using CH.Toolkit.Sql;
using CH.Toolkit.Types;
using SnapshotMigrations;

// ─────────────────────────────────────────────────────────────────────────────
//  CH.Toolkit — Snapshot Migrations Sample
//
//  This sample demonstrates the full snapshot-based migration workflow without
//  ever opening a connection to ClickHouse:
//
//    1. Load the previous snapshot (here: built in-memory; in a real project
//       it lives as a generated *.snapshot.cs file in your Migrations/ folder).
//    2. Build the current desired schema from a SchemaContext class — no DB
//       introspection, no Program.cs fluent chains.
//    3. Run SchemaDiffer.Diff to compute the operations needed to evolve from
//       the previous snapshot to the current desired state.
//    4. Generate fresh snapshot C# files and write them to disk so you can
//       commit them alongside the migration.
// ─────────────────────────────────────────────────────────────────────────────

const string database = "analytics";
const string previousMigrationId = "20240101000000";
var newMigrationId = DateTime.UtcNow.ToString("yyyyMMddHHmmss");

WriteHeader("CH.Toolkit — Snapshot Migrations Sample");

// ─────────────────────────────────────────────────────────────────────────────
// Step 1: Load the previous snapshot.
//
// In a real project this is a generated `Snapshot_*.cs` file inheriting from
// SchemaSnapshot, discovered via SnapshotDiscovery.FromAssembly(...). For the
// sample we materialise the same DatabaseSchema in-memory so the demo is
// self-contained and runnable on first checkout.
// ─────────────────────────────────────────────────────────────────────────────
WriteStep("Step 1", $"Load the previous snapshot ({previousMigrationId})");

var previousSnapshot = BuildPreviousSnapshotSchema(database);
PrintSchemaSummary("  previous", previousSnapshot);

// ─────────────────────────────────────────────────────────────────────────────
// Step 2: Build the current desired schema from the SchemaContext class.
//
// AnalyticsSchema lives in AnalyticsSchema.cs and is the canonical, declarative
// home for the database model. Its OnModelCreating method is the *one* place
// you describe your tables; everything else (this Program.cs, the snapshot
// files, the future CLI integration) reads from it.
// ─────────────────────────────────────────────────────────────────────────────
WriteStep("Step 2", "Build the current desired schema from SchemaContext");

var context = new AnalyticsSchema();
var desiredSchema = context.BuildSchema();
PrintSchemaSummary("  desired ", desiredSchema);

// ─────────────────────────────────────────────────────────────────────────────
// Step 3: Compute the diff — entirely offline, no ClickHouse connection.
//
// SchemaDiffer takes (desired, current) and returns the list of operations
// needed to transform `current` into `desired`. Because both inputs are pure
// DatabaseSchema records, this works without ever talking to a database.
// ─────────────────────────────────────────────────────────────────────────────
WriteStep("Step 3", "Diff offline (no ClickHouse connection required)");

var differ = new SchemaDiffer();
var operations = differ.Diff(desired: desiredSchema, current: previousSnapshot);

Console.WriteLine($"  SchemaDiffer.Diff produced {operations.Count} operation(s):");
Console.WriteLine();
foreach (var op in operations)
    Console.WriteLine("    " + DescribeOperation(op));
Console.WriteLine();

// ─────────────────────────────────────────────────────────────────────────────
// Step 4: Generate snapshot files for both versions.
//
// SnapshotCodeGenerator turns any DatabaseSchema into a `.snapshot.cs` file
// containing a `SchemaSnapshot` subclass. We write both:
//   - the previous snapshot (so you can see what's already committed), and
//   - the new snapshot (so you can see what you'd commit alongside the
//     migration that contains the operations from Step 3).
// ─────────────────────────────────────────────────────────────────────────────
WriteStep("Step 4", "Emit snapshot files (commit these alongside your migration)");

var generator = new SnapshotCodeGenerator();
var snapshotsDir = Path.Combine(AppContext.BaseDirectory, "Snapshots");
Directory.CreateDirectory(snapshotsDir);

var prevFile = generator.Generate(
    previousSnapshot,
    previousMigrationId,
    new SnapshotCodeGenerationOptions(Namespace: "SnapshotMigrations.Snapshots"));
WriteSnapshotFile(snapshotsDir, prevFile);

var newFile = generator.Generate(
    desiredSchema,
    newMigrationId,
    new SnapshotCodeGenerationOptions(Namespace: "SnapshotMigrations.Snapshots"));
WriteSnapshotFile(snapshotsDir, newFile);

Console.WriteLine();
Console.WriteLine("  Both files are pure C#:");
Console.WriteLine("    - Type-checked at compile time, so a typo in your snapshot won't slip through.");
Console.WriteLine("    - Reviewable in PRs — reviewers see the cumulative schema delta, not just ops.");
Console.WriteLine("    - Discoverable at runtime via SnapshotDiscovery.FromAssembly(typeof(*).Assembly).");

// ─────────────────────────────────────────────────────────────────────────────
// Bonus: a peek at what the generated snapshot file looks like.
// ─────────────────────────────────────────────────────────────────────────────
WriteStep("Bonus", $"First 30 lines of {newFile.FileName}");
var lines = newFile.Content.Split('\n');
for (var i = 0; i < Math.Min(30, lines.Length); i++)
    Console.WriteLine("  │ " + lines[i].TrimEnd('\r'));
if (lines.Length > 30)
    Console.WriteLine($"  │ ... ({lines.Length - 30} more lines)");

Console.WriteLine();
Console.WriteLine("Done. In a real project, the next `add-migration` would diff against the");
Console.WriteLine("latest snapshot file from disk instead of introspecting the live database.");

// ═════════════════════════════════════════════════════════════════════════════
// Helpers
// ═════════════════════════════════════════════════════════════════════════════

static DatabaseSchema BuildPreviousSnapshotSchema(string databaseName) =>
    // Represents the analytics database as it existed at migration 20240101000000:
    // a single events table with the bare-minimum columns and a MergeTree engine.
    // No country column, no revenue column, no skipping index, no user_profiles table.
    new DatabaseSchema(
        Name: databaseName,
        Tables:
        [
            new TableSchema(
                Name: "events",
                Columns:
                [
                    new ColumnSchema("event_id", new ChUuid()),
                    new ColumnSchema("user_id", new ChInt64()),
                    new ColumnSchema("event_name", new ChString()),
                    new ColumnSchema("timestamp", new ChDateTime()),
                ],
                Engine: new EngineSchema(
                    EngineName: "MergeTree",
                    OrderBy: ["timestamp", "event_id"],
                    PartitionBy: ["toYYYYMM(timestamp)"]))
        ]);

static void PrintSchemaSummary(string label, DatabaseSchema schema)
{
    Console.WriteLine($"{label}: database '{schema.Name}'");
    foreach (var table in schema.Tables)
    {
        var indexNote = table.Indexes.Count > 0 ? $", {table.Indexes.Count} index(es)" : "";
        var commentNote = table.Comment is not null ? " [commented]" : "";
        Console.WriteLine($"           - {table.Name,-15} ({table.Columns.Count} columns, {table.Engine.EngineName}{indexNote}){commentNote}");
    }
    if (schema.MaterializedViews.Count > 0)
        Console.WriteLine($"           - {schema.MaterializedViews.Count} materialized view(s)");
    if (schema.Dictionaries.Count > 0)
        Console.WriteLine($"           - {schema.Dictionaries.Count} dictionary/dictionaries");
    Console.WriteLine();
}

static string DescribeOperation(SchemaOperation op) => op switch
{
    CreateTableOp ct =>
        $"+ CreateTable        {ct.Table.Name,-20} ({ct.Table.Columns.Count} columns, {ct.Table.Engine.EngineName})",
    DropTableOp dt =>
        $"- DropTable          {dt.TableName}",
    AddColumnOp ac =>
        $"+ AddColumn          {ac.TableName}.{ac.Column.Name} ({ac.Column.Type.ToSql()})",
    DropColumnOp dc =>
        $"- DropColumn         {dc.TableName}.{dc.ColumnName}",
    AlterColumnOp alc =>
        $"~ AlterColumn        {alc.TableName}.{alc.NewColumn.Name} ({alc.OldColumn.Type.ToSql()} -> {alc.NewColumn.Type.ToSql()})",
    RenameColumnOp rc =>
        $"~ RenameColumn       {rc.TableName}: {rc.OldName} -> {rc.NewName}",
    AddIndexOp ai =>
        $"+ AddIndex           {ai.TableName}.{ai.Index.Name} ({ai.Index.Type}, granularity {ai.Index.Granularity})",
    DropIndexOp di =>
        $"- DropIndex          {di.TableName}.{di.IndexName}",
    AddProjectionOp ap =>
        $"+ AddProjection      {ap.TableName}.{ap.Projection.Name}",
    DropProjectionOp dp =>
        $"- DropProjection     {dp.TableName}.{dp.ProjectionName}",
    ModifyOrderByOp mo =>
        $"~ ModifyOrderBy      {mo.TableName}: {string.Join(", ", mo.NewOrderBy)}",
    ModifyTtlOp mt =>
        $"~ ModifyTtl          {mt.TableName}",
    ModifySettingOp ms =>
        $"~ ModifySetting      {ms.TableName}.{ms.Key} = {ms.Value}",
    ResetSettingOp rs =>
        $"~ ResetSetting       {rs.TableName}.{rs.Key}",
    ModifyTableCommentOp mtc =>
        $"~ ModifyTableComment {mtc.TableName} -> {mtc.Comment ?? "(cleared)"}",
    ModifyColumnCommentOp mcc =>
        $"~ ModifyColumnComment {mcc.TableName}.{mcc.ColumnName} -> {mcc.Comment ?? "(cleared)"}",
    CreateMaterializedViewOp cmv =>
        $"+ CreateMaterializedView {cmv.View.Name}",
    DropMaterializedViewOp dmv =>
        $"- DropMaterializedView {dmv.ViewName}",
    AlterMaterializedViewOp amv =>
        $"~ AlterMaterializedView {amv.ViewName}",
    CreateDictionaryOp cd =>
        $"+ CreateDictionary   {cd.Dictionary.Name}",
    DropDictionaryOp dd =>
        $"- DropDictionary     {dd.DictionaryName}",
    UnsupportedEngineChangeOp uec =>
        $"! UnsupportedEngineChange {uec.TableName}.{uec.Field} ({uec.Current} -> {uec.Desired}) — manual migration required",
    RawSqlOp raw =>
        $"  RawSql              {Truncate(raw.Sql, 60)}",
    _ => $"  {op.GetType().Name}"
};

static string Truncate(string s, int max) =>
    s.Length <= max ? s : s[..(max - 3)] + "...";

static void WriteSnapshotFile(string dir, GeneratedFile file)
{
    var path = Path.Combine(dir, file.FileName);
    File.WriteAllText(path, file.Content);
    Console.WriteLine($"  wrote {file.FileName,-50} ({file.Content.Length:N0} bytes) -> {path}");
}

static void WriteHeader(string title)
{
    var bar = new string('═', title.Length + 4);
    Console.WriteLine();
    Console.WriteLine(bar);
    Console.WriteLine($"  {title}  ");
    Console.WriteLine(bar);
    Console.WriteLine();
}

static void WriteStep(string label, string description)
{
    Console.WriteLine();
    Console.WriteLine($"─── {label}: {description} ───");
    Console.WriteLine();
}
