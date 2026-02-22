# ClickHouseSharp

Meta-package that bundles all ClickHouseSharp libraries into a single reference. This is the convenience package for users who want access to every component.

## Included Packages

- `ClickHouseSharp.Types` -- type system (40+ ClickHouse types)
- `ClickHouseSharp.Sql` -- SQL AST and ClickHouse renderer
- `ClickHouseSharp.Schema` -- schema model and DDL compiler
- `ClickHouseSharp.Modeling` -- fluent schema builder
- `ClickHouseSharp.Query` -- LINQ-style query builder
- `ClickHouseSharp.Data` -- ClickHouseContext and typed sets
- `ClickHouseSharp.Introspection` -- schema introspection from a live database
- `ClickHouseSharp.Migrations` -- schema diffing, code generation, and migration runner

## Usage

Add a single package reference to get everything:

```xml
<PackageReference Include="ClickHouseSharp" />
```

Then use any namespace from the included packages:

```csharp
using ClickHouseSharp.Modeling;
using ClickHouseSharp.Migrations.Engine;
using ClickHouseSharp.Data;

var schema = new SchemaBuilder()
    .Table<Event>()
        .MergeTree()
        .OrderBy(e => e.Timestamp, e => e.UserId)
    .Build("analytics");
```

If you only need a subset of functionality, reference individual packages instead (e.g., `ClickHouseSharp.Types` or `ClickHouseSharp.Query`) to minimize dependencies.

See the [root README](../../README.md) for full documentation.
