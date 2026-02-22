# ClickHouseSharp.DependencyInjection

ASP.NET Core / Microsoft.Extensions.DependencyInjection integration for ClickHouseSharp.

## Key Types

- `ServiceCollectionExtensions.AddClickHouseSharp` -- registers `MigrationEngine` as a singleton (accepts options object or individual parameters)
- `ServiceCollectionExtensions.AddClickHouseContext` -- registers `ClickHouseContext` as a scoped service for querying
- `ServiceCollectionExtensions.AddClickHouseContext<TContext>` -- registers a custom `ClickHouseContext` subclass
- `ServiceCollectionExtensions.AddClickHouseSharpMigrateOnStartup` -- adds an `IHostedService` that applies pending migrations on application startup

## Dependencies

Migrations, Data + ClickHouse.Driver, Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Hosting.Abstractions, Microsoft.Extensions.Logging.Abstractions

## Usage

```csharp
using ClickHouseSharp.DependencyInjection;

// Register migration engine
builder.Services.AddClickHouseSharp(
    connectionString: "Host=localhost;Port=9000",
    database: "analytics");

// Register ClickHouseContext for querying
builder.Services.AddClickHouseContext(
    connectionString: "Host=localhost;Port=9000",
    database: "analytics");

// Auto-migrate on startup
builder.Services.AddClickHouseSharpMigrateOnStartup(
    migrationsAssembly: typeof(Program).Assembly);
```

See the [root README](../../README.md) for full documentation.
