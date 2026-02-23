# CH.Toolkit

Meta-package that bundles all CH.Toolkit libraries into a single reference. This is the convenience package for users who want access to every component.

## Included Packages

- `CH.Toolkit.Types` -- type system (40+ ClickHouse types)
- `CH.Toolkit.Sql` -- SQL AST and ClickHouse renderer
- `CH.Toolkit.Schema` -- schema model and DDL compiler
- `CH.Toolkit.Modeling` -- fluent schema builder
- `CH.Toolkit.Query` -- LINQ-style query builder
- `CH.Toolkit.Data` -- ClickHouseContext and typed sets
- `CH.Toolkit.Introspection` -- schema introspection from a live database
- `CH.Toolkit.Migrations` -- schema diffing, code generation, and migration runner

## Usage

Add a single package reference to get everything:

```xml
<PackageReference Include="CH.Toolkit" />
```

Then use any namespace from the included packages:

```csharp
using CH.Toolkit.Modeling;
using CH.Toolkit.Migrations.Engine;
using CH.Toolkit.Data;

var schema = new SchemaBuilder()
    .Table<Event>()
        .MergeTree()
        .OrderBy(e => e.Timestamp, e => e.UserId)
    .Build("analytics");
```

If you only need a subset of functionality, reference individual packages instead (e.g., `CH.Toolkit.Types` or `CH.Toolkit.Query`) to minimize dependencies.

See the [root README](../../README.md) for full documentation.
