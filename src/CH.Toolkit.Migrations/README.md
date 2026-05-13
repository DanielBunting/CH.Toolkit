# CH.Toolkit.Migrations

Schema diffing, migration code generation, and migration runner for ClickHouse.

## Key Types

- `MigrationBase` -- abstract base class for migrations with `Up`/`Down` methods
- `MigrationBuilder` -- fluent API for defining schema operations (CreateTable, AddColumn, AlterColumn, Sql, etc.)
- `MigrationTableBuilder` -- fluent table definition with engine, OrderBy, PartitionBy, TTL, indexes, projections
- `SchemaDiffer` -- compares two `DatabaseSchema` instances and produces `SchemaOperation[]`
- `MigrationCodeGenerator` -- generates C# migration source files from schema operations
- `StepwiseMigrationRunner` -- applies migrations one operation at a time with per-step progress tracking in `_chsharp_migration_steps`, distributed locking, checksum validation, and safety policies. Resumes cleanly from any partial-failure state. Combined with idempotent SQL rendering (`ClickHouseRendererOptions.Idempotent`), the runner can recover from any crash point including the rare race where a DDL succeeds but the per-step record write fails. **Breaking change vs. earlier versions:** the legacy batch-mode `MigrationRunner` has been removed; this is the only runner shipped, and `MigrationEngine.MigrateAsync` now uses it transparently.
- `MigrationEngine` -- top-level orchestrator combining introspection, diffing, code generation, and execution
- `MigrationEngineOptions` -- configuration record (connection string, database, cluster, safety policy, hooks)
- `SafetyPolicy` -- blocks destructive operations (DROP TABLE, DROP COLUMN) by default
- `IDesignTimeSchema` -- interface for defining the desired schema at design time

## Dependencies

Types, Sql, Schema, Introspection + Microsoft.CodeAnalysis.CSharp, Microsoft.Extensions.Logging.Abstractions

## Usage

```csharp
using CH.Toolkit.Migrations.Engine;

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
