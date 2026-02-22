# ClickHouseSharp.Migrations

Schema diffing, migration code generation, and migration runner for ClickHouse.

## Key Types

- `MigrationBase` -- abstract base class for migrations with `Up`/`Down` methods
- `MigrationBuilder` -- fluent API for defining schema operations (CreateTable, AddColumn, AlterColumn, Sql, etc.)
- `MigrationTableBuilder` -- fluent table definition with engine, OrderBy, PartitionBy, TTL, indexes, projections
- `SchemaDiffer` -- compares two `DatabaseSchema` instances and produces `SchemaOperation[]`
- `MigrationCodeGenerator` -- generates C# migration source files from schema operations
- `MigrationRunner` -- applies migrations with distributed locking, checksum validation, and safety policies
- `MigrationEngine` -- top-level orchestrator combining introspection, diffing, code generation, and execution
- `MigrationEngineOptions` -- configuration record (connection string, database, cluster, safety policy, hooks)
- `SafetyPolicy` -- blocks destructive operations (DROP TABLE, DROP COLUMN) by default
- `IDesignTimeSchema` -- interface for defining the desired schema at design time

## Dependencies

Types, Sql, Schema, Introspection + Microsoft.CodeAnalysis.CSharp, Microsoft.Extensions.Logging.Abstractions

## Usage

```csharp
using ClickHouseSharp.Migrations.Engine;

var engine = new MigrationEngine(new MigrationEngineOptions
{
    ConnectionString = "Host=localhost;Port=9000",
    ConnectionFactory = myConnectionFactory,
    Database = "analytics"
});

// Apply all pending migrations from a list
var result = await engine.MigrateAsync(migrations);
Console.WriteLine($"Applied: {result.Applied.Count}, Skipped: {result.Skipped.Count}");
```

See the [root README](../../README.md) for full documentation.
