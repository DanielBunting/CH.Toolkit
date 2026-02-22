# ClickHouseSharp.Modeling

Fluent schema builder for defining ClickHouse database schemas from C# models.

## Key Types

- `SchemaBuilder` -- entry point; defines tables, materialized views, and dictionaries
- `TableBuilder<T>` -- configures a table from the properties of `T` (engine, ORDER BY, partitioning, TTL, indexes, projections)
- `ColumnBuilder<T>` -- overrides column type, default, codec, TTL, and comment for individual properties
- `MaterializedViewBuilder` -- defines materialized views with LINQ or raw SQL select queries
- `DictionaryBuilder` -- defines external dictionaries with source, layout, and lifetime

## Dependencies

Schema, Query, Types

## Usage

```csharp
using ClickHouseSharp.Modeling;

var schema = new SchemaBuilder()
    .Table<Event>()
        .MergeTree()
        .OrderBy(e => new { e.Timestamp, e.UserId })
        .PartitionByMonth(e => e.Timestamp)
        .Column(e => e.EventType).LowCardinalityString().Table
        .Column(e => e.Value).Default("0").Codec("ZSTD").Table
        .Index("idx_type", "event_type", "set(100)", 4)
        .Ttl("timestamp + INTERVAL 90 DAY", "DELETE")
    .Build("analytics");
```

Column names are automatically converted to snake_case. The builder supports
all MergeTree-family engines, replicated variants, Log/Memory/Null, and
utility engines (Distributed, Buffer, etc.).

See the [root README](../../README.md) for full documentation.
