using ClickHouseSharp.Migrations;
using ClickHouseSharp.Migrations.Diff;
using ClickHouseSharp.Migrations.Engine;
using ClickHouseSharp.Migrations.Runner;
using CustomMigrations.Migrations;
using ClickHouse.Driver.ADO;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Data.Common;

// ---------------------------------------------------------------------------
// CustomMigrations Sample
//
// Demonstrates how to write hand-crafted MigrationBase subclasses and run them
// through MigrationEngine.
//
// Set CLICKHOUSE_CONNECTION_STRING to override the default connection:
//   export CLICKHOUSE_CONNECTION_STRING="Host=localhost;Port=8123;Username=default;Password=secret"
//
// Or start a fresh instance:
//   docker run -d -p 8123:8123 -p 9000:9000 --name ch-sample \
//     -e CLICKHOUSE_DEFAULT_ACCESS_MANAGEMENT=1 clickhouse/clickhouse-server:25.3
// ---------------------------------------------------------------------------

// Collect all migrations in the order they should be applied.
// MigrationEngine sorts by Id, so the timestamp-based Ids ensure correct ordering.
List<MigrationBase> migrations =
[
    new Migration_20240101_CreateEventsTable(),
    new Migration_20240201_AddUserProfileTable(),
    new Migration_20240301_CreateAggregateView(),
    new Migration_20240401_AlterEventsTable(),
];

// ---------------------------------------------------------------------------
// Configure the migration engine
// ---------------------------------------------------------------------------

var connectionString = Environment.GetEnvironmentVariable("CLICKHOUSE_CONNECTION_STRING")
    ?? "Host=localhost;Port=8123";

// Safety policy: by default, destructive operations are blocked.
// For development or controlled environments, you can selectively allow them.
var devSafetyPolicy = new SafetyPolicy
{
    AllowDropTable = true,
    AllowDropColumn = true,
    AllowDropMaterializedView = true,
    AllowDropDictionary = true,
    // AllowEngineChange and AllowTypeNarrowing remain false for safety
};

// For production, use the default (restrictive) policy:
// var prodSafetyPolicy = SafetyPolicy.Default;

var options = new MigrationEngineOptions
{
    ConnectionString = connectionString,
    ConnectionFactory = new SampleConnectionFactory(),
    Database = "analytics",
    SafetyPolicy = devSafetyPolicy,
    LoggerFactory = NullLoggerFactory.Instance,

    // Lock options control the distributed migration lock behavior.
    // Useful when multiple instances might run migrations concurrently.
    LockOptions = new MigrationLockOptions
    {
        HeartbeatInterval = TimeSpan.FromSeconds(30),
        StalenessThreshold = TimeSpan.FromMinutes(2),
        MaxRetries = 10,
        RetryDelay = TimeSpan.FromSeconds(5),
    },
};

// For cluster mode, set the ClusterName so DDL statements include ON CLUSTER:
// var clusterOptions = options with { ClusterName = "my_cluster" };

var engine = new MigrationEngine(options);

// ---------------------------------------------------------------------------
// Run migrations
// ---------------------------------------------------------------------------

Console.WriteLine("CustomMigrations Sample");
Console.WriteLine("=======================");
Console.WriteLine();
Console.WriteLine($"Database: {options.Database}");
Console.WriteLine($"Migrations to apply: {migrations.Count}");

foreach (var m in migrations)
{
    Console.WriteLine($"  [{m.Id}] {m.Name}");
}

Console.WriteLine();

try
{
    // Ensure the target database exists
    await using var conn = new ClickHouseConnection(connectionString);
    await conn.OpenAsync();
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = $"CREATE DATABASE IF NOT EXISTS {options.Database}";
    await cmd.ExecuteNonQueryAsync();

    Console.WriteLine("Applying migrations...");
    MigrationResult result = await engine.MigrateAsync(migrations);

    Console.WriteLine($"  Applied: {result.Applied.Count}");
    Console.WriteLine($"  Skipped: {result.Skipped.Count}");

    if (result.Success)
    {
        Console.WriteLine();
        Console.WriteLine("All migrations applied successfully!");
    }
    else
    {
        Console.WriteLine($"  Error: {result.Error}");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"Could not connect to ClickHouse: {ex.Message.Split('\n')[0]}");
    Console.WriteLine();
    Console.WriteLine("To run this sample, set the connection string:");
    Console.WriteLine("  export CLICKHOUSE_CONNECTION_STRING=\"Host=localhost;Port=8123;Username=default;Password=yourpass\"");
    Console.WriteLine();
    Console.WriteLine("Or start a fresh instance:");
    Console.WriteLine("  docker run -d -p 8123:8123 -p 9000:9000 --name ch-sample \\");
    Console.WriteLine("    -e CLICKHOUSE_DEFAULT_ACCESS_MANAGEMENT=1 clickhouse/clickhouse-server:25.3");
}

// ---------------------------------------------------------------------------
// IDbConnectionFactory implementation using ClickHouse.Driver.
// In production, use AddClickHouseSharp() from the DependencyInjection package.
// ---------------------------------------------------------------------------
internal sealed class SampleConnectionFactory : IDbConnectionFactory
{
    public DbConnection CreateConnection(string connectionString)
        => new ClickHouseConnection(connectionString);
}
