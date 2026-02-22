# ClickHouseSharp.Introspection

Schema introspection -- reads existing table, column, engine, index, projection, materialized view, and dictionary definitions from a live ClickHouse database.

## Key Types

- `SchemaIntrospector` -- connects to ClickHouse via `DbConnection` and returns a `DatabaseSchema` by querying `system.tables`, `system.columns`, `system.data_skipping_indices`, `system.projections`, and `system.dictionaries`
- `CreateTableParser` -- parses `CREATE TABLE` DDL strings to extract engine settings, TTL clauses, and materialized view structure

## Dependencies

Schema, Types, Sql, ClickHouse.Driver

## Usage

```csharp
using ClickHouse.Driver;
using ClickHouseSharp.Introspection;

await using var connection = new ClickHouseConnection("Host=localhost;Port=9000");
var introspector = new SchemaIntrospector(connection);

// Introspect all tables in a database
DatabaseSchema schema = await introspector.IntrospectAsync("analytics");

// Introspect specific tables only
DatabaseSchema partial = await introspector.IntrospectAsync(
    "analytics", new[] { "event", "user" });
```

The returned `DatabaseSchema` is the same record type used by the Modeling
and Migrations packages, so introspected schemas can be directly diffed
against builder-defined schemas to generate migrations.

See the [root README](../../README.md) for full documentation.
