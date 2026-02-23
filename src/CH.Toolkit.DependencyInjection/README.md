# CH.Toolkit.DependencyInjection

ASP.NET Core / Microsoft.Extensions.DependencyInjection integration for CH.Toolkit.

## Key Types

- `ServiceCollectionExtensions.AddClickHouse` -- registers `MigrationEngine` as a singleton (accepts options object or individual parameters)
- `ServiceCollectionExtensions.AddClickHouseContext` -- registers `ClickHouseContext` as a scoped service for querying
- `ServiceCollectionExtensions.AddClickHouseContext<TContext>` -- registers a custom `ClickHouseContext` subclass
- `ServiceCollectionExtensions.AddClickHouseMigrateOnStartup` -- adds an `IHostedService` that applies pending migrations on application startup

## Dependencies

Migrations, Data + ClickHouse.Driver, Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Hosting.Abstractions, Microsoft.Extensions.Logging.Abstractions

## Usage

```csharp
using CH.Toolkit.DependencyInjection;

// Register migration engine
builder.Services.AddClickHouse(
    connectionString: "Host=localhost;Port=9000",
    database: "analytics");

// Register ClickHouseContext for querying
builder.Services.AddClickHouseContext(
    connectionString: "Host=localhost;Port=9000",
    database: "analytics");

// Auto-migrate on startup
builder.Services.AddClickHouseMigrateOnStartup(
    migrationsAssembly: typeof(Program).Assembly);
```

See the [root README](../../README.md) for full documentation.
