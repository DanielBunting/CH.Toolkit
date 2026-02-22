# ClickHouseSharp.Cli

Command-line tool for ClickHouseSharp schema migrations. This is a .NET global tool, not a library.

## Installation

```bash
dotnet tool install -g ClickHouseSharp.Cli
```

## Commands

- `clickhouse-sharp init` -- initialize a new project with a `clickhouse-sharp.json` config file
- `clickhouse-sharp add-migration` -- diff the current database against your desired schema and generate a C# migration
- `clickhouse-sharp migrate` -- apply all pending migrations to the database
- `clickhouse-sharp status` -- show applied and pending migration status
- `clickhouse-sharp sql` -- generate SQL preview from migration files (for review only)
- `clickhouse-sharp scaffold` -- reverse-engineer schema from an existing ClickHouse database

## Global Options

- `--connection` -- ClickHouse connection string (overrides config file)
- `--database` -- target database name (overrides config file)
- `--cluster` -- cluster name for ON CLUSTER DDL (overrides config file)

## Configuration

Settings are read from `clickhouse-sharp.json` in the working directory (created by `init`). CLI flags override config file values.

## Dependencies

Introspection, Migrations + System.CommandLine, ClickHouse.Driver

## Example

```bash
clickhouse-sharp init --connection "Host=localhost;Port=9000" --database analytics
clickhouse-sharp add-migration --name AddEventsTable
clickhouse-sharp migrate
clickhouse-sharp status
```

See the [root README](../../README.md) for full documentation.
