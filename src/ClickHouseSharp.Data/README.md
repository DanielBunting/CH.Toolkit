# ClickHouseSharp.Data

Data access layer providing a connection-scoped context for querying and writing data to ClickHouse.

## Key Types

- `ClickHouseContext` -- main entry point; manages connections and provides typed query/insert operations
- `ClickHouseContextOptions` -- configuration record with connection string, database, naming convention, and batch size
- `ClickHouseSet<T>` -- typed reference to a table; supports `AsQueryable()`, `ToListAsync()`, and `InsertAsync()`
- `ClickHouseQueryExecutionExtensions` -- extension methods: `ToListAsync()`, `FirstOrDefaultAsync()`, `CountAsync()` on `IClickHouseQueryable<T>`

## Dependencies

- `ClickHouseSharp.Query`
- `ClickHouseSharp.Types`
- `ClickHouse.Driver` (ADO.NET driver)

## Usage

```csharp
using ClickHouseSharp.Data;

await using var ctx = new ClickHouseContext(new ClickHouseContextOptions
{
    ConnectionString = "Host=localhost;Port=9000",
    Database = "analytics"
});

// Typed set with LINQ-style queries
var events = ctx.Set<Event>();
var recent = await events.AsQueryable()
    .Where(e => e.Timestamp > DateTime.UtcNow.AddDays(-7))
    .ToListAsync(ctx);

// Bulk insert
await events.InsertAsync(newEvents);

// Raw SQL
var results = await ctx.QueryAsync<Event>("SELECT * FROM analytics.event");
```

See the [root README](../../README.md) for full project documentation.
