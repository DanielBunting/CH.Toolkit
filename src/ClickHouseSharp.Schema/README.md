# ClickHouseSharp.Schema

Schema model records and DDL compiler for ClickHouse databases, tables, materialized views, and dictionaries.

## Key Types

- `DatabaseSchema` -- top-level record containing tables, materialized views, and dictionaries
- `TableSchema` -- table definition with columns, engine, indexes, and projections
- `ColumnSchema` -- column definition with type, default, codec, TTL, and key membership
- `EngineSchema` -- table engine configuration (MergeTree, ReplacingMergeTree, etc.)
- `MaterializedViewSchema` -- materialized view definition with select query and optional target table
- `DictionarySchema` -- external dictionary with source, layout, lifetime, and attributes
- `DdlCompiler` -- converts schema records into SQL AST nodes (`SqlNode`) for rendering
- `DdlOptions` -- compiler options: cluster name, `IF [NOT] EXISTS` behavior

## Dependencies

- `ClickHouseSharp.Types`
- `ClickHouseSharp.Sql`

## Usage

```csharp
using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;

// Define a table schema
var table = new TableSchema("events",
    Columns: [
        new ColumnSchema("timestamp", new ChDateTime(), IsInSortKey: true),
        new ColumnSchema("user_id", new ChString()),
        new ColumnSchema("value", new ChInt32())
    ],
    Engine: new EngineSchema("MergeTree", OrderBy: ["timestamp"]));

// Compile to SQL AST and render
var compiler = new DdlCompiler(new DdlOptions { ClusterName = "prod" });
var node = compiler.CompileCreateTable(table, database: "analytics");
var sql = new ClickHouseSqlRenderer().Render(node);
```

See the [root README](../../README.md) for full project documentation.
