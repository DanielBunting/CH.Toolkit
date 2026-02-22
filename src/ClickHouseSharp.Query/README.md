# ClickHouseSharp.Query

LINQ-style and fluent query builders for ClickHouse with full support for ClickHouse-specific SQL features.

## Key Types

- `Query` -- static entry point: `Query.From<T>()` creates a typed `IClickHouseQueryable<T>`
- `IClickHouseQueryable<T>` -- extends `IOrderedQueryable<T>` with `ToSql()`
- `ClickHouseQueryExtensions` -- ClickHouse-specific LINQ operators (Prewhere, Final, Sample, LimitBy, ArrayJoin, WithTotals, Setting, DistinctOn)
- `FluentQueryBuilder` -- string-based fluent builder with `From()`, `Select()`, `Where()`, joins, CTEs, set operations, and `ToSql()`
- `Ch` -- function stubs for ClickHouse functions usable in LINQ expressions (aggregates, date/time, hashing, window functions, dictionary lookups, raw SQL)
- `ChWindow` -- extension methods for window function OVER clauses in LINQ expressions

## Dependencies

Sql, Types

## Usage (LINQ)

```csharp
using ClickHouseSharp.Query;

string sql = Query.From<Event>("analytics", "event")
    .Where(e => e.Timestamp > DateTime.UtcNow.AddDays(-7))
    .OrderByDescending(e => e.Timestamp)
    .Select(e => new { e.UserId, e.EventType, e.Value })
    .Take(100)
    .ToSql();
```

## Usage (Fluent)

```csharp
string sql = FluentQueryBuilder
    .From("analytics", "event")
    .Select("user_id", "count() AS cnt")
    .Prewhere("timestamp > now() - INTERVAL 7 DAY")
    .GroupBy("user_id")
    .OrderByDesc("cnt")
    .Limit(100)
    .ToSql();
```

See the [root README](../../README.md) for full documentation.
