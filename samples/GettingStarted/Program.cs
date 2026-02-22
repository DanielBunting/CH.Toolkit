using System.Data.Common;
using ClickHouse.Driver.ADO;
using ClickHouseSharp.Data;
using ClickHouseSharp.Migrations.Engine;
using ClickHouseSharp.Modeling;
using ClickHouseSharp.Query;
using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using GettingStarted;

// ---------------------------------------------------------------------------
// ClickHouseSharp Getting Started Sample
//
// This sample demonstrates the basic end-to-end workflow:
//   1. Define models (see Models.cs)
//   2. Build a schema using the fluent SchemaBuilder
//   3. Diff the schema to generate migration operations
//   4. Apply the DDL to create the tables
//   5. Insert data using ClickHouseContext
//   6. Query data using LINQ-style queries and ClickHouseSet
//
// Set CLICKHOUSE_CONNECTION_STRING to override the default connection:
//   export CLICKHOUSE_CONNECTION_STRING="Host=localhost;Port=8123;Username=default;Password=secret"
//
// Or start a fresh instance with no password:
//   docker run -d -p 8123:8123 -p 9000:9000 --name ch-sample \
//     -e CLICKHOUSE_DEFAULT_ACCESS_MANAGEMENT=1 clickhouse/clickhouse-server:24.8
// ---------------------------------------------------------------------------

var connectionString = Environment.GetEnvironmentVariable("CLICKHOUSE_CONNECTION_STRING")
    ?? "Host=localhost;Port=8123";
const string database = "getting_started";

Console.WriteLine("=== ClickHouseSharp Getting Started ===");
Console.WriteLine();

// ---------------------------------------------------------------------------
// Step 1: Define the desired schema using the fluent SchemaBuilder.
//
// SchemaBuilder.Table<T>() reflects the CLR type's properties to build
// column definitions. PascalCase properties map to snake_case columns.
// You can override engine type, ORDER BY, PARTITION BY, column types, etc.
// ---------------------------------------------------------------------------
Console.WriteLine("Step 1: Defining schema...");

var builder = new SchemaBuilder();

// Events table: MergeTree engine, partitioned by month, ordered by timestamp + event_id
builder.Table<Event>("events")
    .MergeTree()
    .PartitionByMonth(e => e.Timestamp)
    .OrderBy(e => new { e.Timestamp, e.EventId })
    .Column(e => e.EventName).LowCardinalityString().Table
    .Column(e => e.Properties).Default("'{}'");

// User profiles table: ReplacingMergeTree deduplicates by ORDER BY key,
// keeping the row with the latest updated_at value
builder.Table<UserProfile>("user_profiles")
    .ReplacingMergeTree(u => u.UpdatedAt)
    .OrderBy(u => u.UserId);

var schema = builder.Build(database);

Console.WriteLine($"  Defined {schema.Tables.Count} table(s) in database '{database}':");
foreach (var table in schema.Tables)
{
    Console.WriteLine($"    - {table.Name} ({table.Columns.Count} columns, engine: {table.Engine.EngineName})");
}
Console.WriteLine();

// ---------------------------------------------------------------------------
// Step 2: Create a MigrationEngine and diff the desired schema against the
// current database state. This produces a list of SchemaOperations
// (CreateTable, AddColumn, etc.) needed to reach the desired state.
// ---------------------------------------------------------------------------
Console.WriteLine("Step 2: Creating migration engine and computing diff...");

var engineOptions = new MigrationEngineOptions
{
    ConnectionString = connectionString,
    ConnectionFactory = new SampleConnectionFactory(),
    Database = database,
};

var engine = new MigrationEngine(engineOptions);

try
{
    // Ensure the target database exists before diffing
    await using var setupCtx = new ClickHouseContext(new ClickHouseContextOptions
    {
        ConnectionString = connectionString,
        Database = "default",
    });
    await setupCtx.ExecuteAsync($"CREATE DATABASE IF NOT EXISTS {database}");

    var operations = await engine.DiffAsync(schema);

    Console.WriteLine($"  Found {operations.Count} pending operation(s):");
    foreach (var op in operations)
    {
        Console.WriteLine($"    - {op.GetType().Name}");
    }
    Console.WriteLine();

    // ---------------------------------------------------------------------------
    // Step 3: Generate migration code.
    //
    // In a real project you would use the CLI:
    //   chsharp add-migration --name InitialCreate
    //   chsharp migrate
    //
    // Here we show the programmatic API for illustration.
    // ---------------------------------------------------------------------------
    if (operations.Count > 0)
    {
        Console.WriteLine("Step 3: Generating migration code...");
        var migrationSet = engine.GenerateMigration("InitialCreate", operations);
        Console.WriteLine($"  Generated {migrationSet.Migrations.Count} migration file(s):");
        foreach (var migration in migrationSet.Migrations)
        {
            Console.WriteLine($"    - {migration.MigrationId}_{migration.MigrationName} ({migration.FileName})");
        }
        Console.WriteLine();
    }

    // ---------------------------------------------------------------------------
    // Step 4: Apply DDL to create the tables.
    //
    // In production, use engine.MigrateAsync() with migration classes.
    // Here we demonstrate the Schema -> DdlCompiler -> SqlNode -> SQL pipeline.
    // ---------------------------------------------------------------------------
    Console.WriteLine("Step 4: Applying DDL...");

    var compiler = new DdlCompiler();
    var renderer = new ClickHouseSqlRenderer();

    await using var ctx = new ClickHouseContext(new ClickHouseContextOptions
    {
        ConnectionString = connectionString,
        Database = database,
    });

    foreach (var table in schema.Tables)
    {
        var node = compiler.CompileCreateTable(table, database);
        var sql = renderer.Render(node);
        await ctx.ExecuteAsync(sql);
        Console.WriteLine($"  Created table: {table.Name}");
    }
    Console.WriteLine();

    // ---------------------------------------------------------------------------
    // Step 5: Insert data using ClickHouseContext.
    //
    // ClickHouseContext provides Set<T>() for typed table access and
    // BulkInsertAsync for high-throughput inserts.
    // ---------------------------------------------------------------------------
    Console.WriteLine("Step 5: Inserting sample data...");

    var events = new[]
    {
        new Event
        {
            EventId = Guid.NewGuid(),
            UserId = 1,
            EventName = "page_view",
            Timestamp = DateTime.UtcNow,
            Properties = """{"page": "/home"}""",
        },
        new Event
        {
            EventId = Guid.NewGuid(),
            UserId = 2,
            EventName = "button_click",
            Timestamp = DateTime.UtcNow,
            Properties = """{"button": "signup"}""",
        },
    };

    await ctx.BulkInsertAsync("events", events);
    Console.WriteLine($"  Inserted {events.Length} events.");
    Console.WriteLine();

    // ---------------------------------------------------------------------------
    // Step 6: Query data using ClickHouseSet and LINQ-style API.
    //
    // Set<T>() returns a ClickHouseSet that can list all rows or build
    // queries using AsQueryable() with Where, Select, OrderBy, Take, etc.
    // ---------------------------------------------------------------------------
    Console.WriteLine("Step 6: Querying data...");

    // Simple: fetch all events
    var allEvents = await ctx.Set<Event>("events").ToListAsync();
    Console.WriteLine($"  Total events: {allEvents.Count}");

    // LINQ-style: filter and project with ToSql() to see the generated SQL
    var query = ctx.Set<Event>("events")
        .AsQueryable()
        .Where(e => e.EventName == "page_view")
        .OrderByDescending(e => e.Timestamp)
        .Take(10);

    var generatedSql = query.ToSql();
    Console.WriteLine($"  Generated SQL: {generatedSql}");

    var pageViews = await ctx.QueryAsync<Event>(generatedSql);
    Console.WriteLine($"  Page views: {pageViews.Count}");

    Console.WriteLine();
    Console.WriteLine("Done! All steps completed successfully.");
}
catch (Exception ex) when (IsConnectionOrServerError(ex))
{
    Console.WriteLine();
    Console.WriteLine($"  [!] ClickHouse error: {ex.Message.Split('\n')[0]}");
    Console.WriteLine();
    Console.WriteLine("  To run this sample, set the connection string:");
    Console.WriteLine("    export CLICKHOUSE_CONNECTION_STRING=\"Host=localhost;Port=8123;Username=default;Password=yourpass\"");
    Console.WriteLine();
    Console.WriteLine("  Or start a fresh instance with no password:");
    Console.WriteLine("    docker run -d -p 8123:8123 -p 9000:9000 --name ch-sample \\");
    Console.WriteLine("      -e CLICKHOUSE_DEFAULT_ACCESS_MANAGEMENT=1 clickhouse/clickhouse-server:24.8");
}

static bool IsConnectionOrServerError(Exception ex)
{
    // Catch ClickHouse server errors (auth, permissions, etc.)
    if (ex.GetType().FullName?.Contains("ClickHouse") == true)
        return true;

    // Catch network-level connection failures
    var msg = ex.Message;
    return msg.Contains("Connection refused", StringComparison.OrdinalIgnoreCase) ||
           msg.Contains("No connection could be made", StringComparison.OrdinalIgnoreCase) ||
           msg.Contains("connect", StringComparison.OrdinalIgnoreCase);
}

// ---------------------------------------------------------------------------
// Simple IDbConnectionFactory implementation for the sample.
// In production, use AddClickHouseSharp() from the DependencyInjection package.
// ---------------------------------------------------------------------------
internal sealed class SampleConnectionFactory : IDbConnectionFactory
{
    public DbConnection CreateConnection(string connectionString)
        => new ClickHouseConnection(connectionString);
}
