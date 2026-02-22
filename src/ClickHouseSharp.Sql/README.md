# ClickHouseSharp.Sql

SQL abstract syntax tree (AST) and ClickHouse-specific SQL renderer using the visitor pattern.

## Key Types

- `SqlNode` -- abstract base record for all AST nodes
- **DDL nodes:** `CreateTableNode`, `AlterTableNode`, `DropTableNode`, `CreateMaterializedViewNode`, `CreateDictionaryNode`
- **DML nodes:** `SelectQueryNode`, `SetOperationQueryNode`, `InsertSelectNode`, `RawSqlNode`
- **Expressions:** `ColumnRefNode`, `LiteralNode`, `FunctionCallNode`, `BinaryOpNode`, `CaseNode`, `CastNode`, `WindowFunctionNode`, `ParameterNode`, `LambdaNode`
- **Supporting:** `ColumnDefNode`, `EngineClause`, `SkippingIndexDef`, `ProjectionDef`, `AlterAction` (and subclasses)
- `SqlVisitor<TResult>` -- abstract visitor base class for traversing the AST
- `ClickHouseSqlRenderer` -- the main visitor implementation; renders `SqlNode` trees into ClickHouse SQL strings

## Dependencies

- `ClickHouseSharp.Types`

## Usage

```csharp
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;

// Build an AST node
var createTable = new CreateTableNode(
    Database: "analytics",
    Table: "events",
    Columns: [new ColumnDefNode("timestamp", new ChDateTime())],
    Engine: new EngineClause("MergeTree", OrderBy: ["timestamp"]));

// Render to SQL
var renderer = new ClickHouseSqlRenderer();
var sql = renderer.Render(createTable);
// CREATE TABLE IF NOT EXISTS `analytics`.`events` ...
```

See the [root README](../../README.md) for full project documentation.
