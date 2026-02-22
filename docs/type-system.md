# ClickHouse Type System

ClickHouseSharp models every ClickHouse type as an immutable C# record inheriting from `ClickHouseType`. Types can be composed (e.g., `Nullable(Array(String))`), parsed from strings, and mapped bidirectionally between CLR and ClickHouse.

## Type Reference

### Integer Types

| Type | SQL | CLR |
|------|-----|-----|
| `ChUInt8` | `UInt8` | `byte` |
| `ChUInt16` | `UInt16` | `ushort` |
| `ChUInt32` | `UInt32` | `uint` |
| `ChUInt64` | `UInt64` | `ulong` |
| `ChUInt128` | `UInt128` | -- |
| `ChUInt256` | `UInt256` | -- |
| `ChInt8` | `Int8` | `sbyte` |
| `ChInt16` | `Int16` | `short` |
| `ChInt32` | `Int32` | `int` |
| `ChInt64` | `Int64` | `long` |
| `ChInt128` | `Int128` | -- |
| `ChInt256` | `Int256` | -- |
| `ChBool` | `Bool` | `bool` |

### Floating-Point & Decimal

| Type | SQL | CLR |
|------|-----|-----|
| `ChFloat32` | `Float32` | `float` |
| `ChFloat64` | `Float64` | `double` |
| `ChDecimal(P, S)` | `Decimal(P, S)` | `decimal` |

### String Types

| Type | SQL | CLR |
|------|-----|-----|
| `ChString` | `String` | `string` |
| `ChFixedString(N)` | `FixedString(N)` | `string` |

### Date & Time

| Type | SQL | CLR |
|------|-----|-----|
| `ChDate` | `Date` | `DateOnly` |
| `ChDate32` | `Date32` | `DateOnly` |
| `ChDateTime(tz?)` | `DateTime` / `DateTime('UTC')` | `DateTime` |
| `ChDateTime64(P, tz?)` | `DateTime64(3)` / `DateTime64(3, 'UTC')` | `DateTimeOffset` |

### UUID & Network

| Type | SQL | CLR |
|------|-----|-----|
| `ChUuid` | `UUID` | `Guid` |
| `ChIPv4` | `IPv4` | `IPAddress` |
| `ChIPv6` | `IPv6` | `IPAddress` |

### Geospatial

| Type | SQL |
|------|-----|
| `ChPoint` | `Point` |
| `ChRing` | `Ring` |
| `ChPolygon` | `Polygon` |
| `ChMultiPolygon` | `MultiPolygon` |

### JSON

| Type | SQL |
|------|-----|
| `ChJson()` | `JSON` |
| `ChJson(MaxDynamicTypes: 8)` | `JSON(max_dynamic_types=8)` |
| `ChJson(MaxDynamicTypes: 8, MaxDynamicPaths: 256)` | `JSON(max_dynamic_types=8, max_dynamic_paths=256)` |

## Compound Type Composition

Compound types wrap other `ClickHouseType` instances and can be nested arbitrarily.

### Nullable

```csharp
new ChNullable(new ChUInt32())         // Nullable(UInt32)
new ChNullable(new ChString())         // Nullable(String)
```

### Array

```csharp
new ChArray(new ChString())           // Array(String)
new ChArray(new ChNullable(new ChInt32()))  // Array(Nullable(Int32))
```

### Map

```csharp
new ChMap(new ChString(), new ChUInt64())              // Map(String, UInt64)
new ChMap(new ChString(), new ChArray(new ChUInt32())) // Map(String, Array(UInt32))
```

### Tuple

```csharp
new ChTuple([new ChString(), new ChInt32(), new ChFloat64()])
// Tuple(String, Int32, Float64)
```

### Enum

```csharp
new ChEnum8([("active", 1), ("inactive", 2)])
// Enum8('active' = 1, 'inactive' = 2)

new ChEnum16([("pending", 0), ("approved", 1), ("rejected", -1)])
// Enum16('pending' = 0, 'approved' = 1, 'rejected' = -1)
```

### LowCardinality

```csharp
new ChLowCardinality(new ChString())  // LowCardinality(String)
```

### Nested

```csharp
new ChNested([("id", new ChUInt64()), ("name", new ChString())])
// Nested(id UInt64, name String)
```

### Aggregate Functions

```csharp
new ChSimpleAggregateFunction("sum", [new ChInt64()])
// SimpleAggregateFunction(sum, Int64)

new ChAggregateFunction("uniq", [new ChString()])
// AggregateFunction(uniq, String)
```

## CLR to ClickHouse Type Mapping

`ClrTypeMapper.FromClr(Type clrType)` automatically maps C# types when building schemas from generic models:

| CLR Type | ClickHouse Type |
|----------|-----------------|
| `bool` | `Bool` |
| `byte` | `UInt8` |
| `sbyte` | `Int8` |
| `short` | `Int16` |
| `ushort` | `UInt16` |
| `int` | `Int32` |
| `uint` | `UInt32` |
| `long` | `Int64` |
| `ulong` | `UInt64` |
| `float` | `Float32` |
| `double` | `Float64` |
| `decimal` | `Decimal(18, 4)` |
| `string` | `String` |
| `DateTime` | `DateTime` |
| `DateTimeOffset` | `DateTime64(3)` |
| `DateOnly` | `Date` |
| `Guid` | `UUID` |
| `IPAddress` | `IPv6` |
| `T?` (Nullable) | `Nullable(...)` |
| `T[]` (Array) | `Array(...)` |
| `Dictionary<K,V>` | `Map(K, V)` |

### ClickHouse to CLR (Reverse)

| ClickHouse Type | CLR Type |
|-----------------|----------|
| `LowCardinality(T)` | Inner type extracted (e.g., `string`) |
| `Enum8` | `sbyte` |
| `Enum16` | `short` |
| `SimpleAggregateFunction` | First argument type or `byte[]` |
| `AggregateFunction` | `byte[]` |

All other types reverse according to the forward mapping table.

## Custom Type Mappings

Override automatic mappings with `TypeMappingOptions`:

```csharp
var options = new TypeMappingOptions()
    .Map<MyCustomType>(new ChString())
    .Map<AnotherType>(() => new ChJson());

var builder = new SchemaBuilder { TypeMappings = options };
// MyCustomType properties now map to String, AnotherType to JSON
```

`TypeMappingOptions` integrates with:
- `SchemaBuilder.TypeMappings` -- used during table schema inference
- `MigrationEngineOptions.TypeMappings` -- used during migration context

Custom mappings are checked first; built-in mappings are the fallback.

## Parsing Types from Strings

`ClickHouseTypeParser.Parse(string)` converts ClickHouse type syntax into `ClickHouseType` objects:

```csharp
ClickHouseTypeParser.Parse("UInt32")                    // ChUInt32
ClickHouseTypeParser.Parse("Nullable(String)")          // ChNullable(ChString)
ClickHouseTypeParser.Parse("Array(Nullable(UInt32))")   // ChArray(ChNullable(ChUInt32))
ClickHouseTypeParser.Parse("DateTime64(3, 'UTC')")      // ChDateTime64(3, "UTC")
ClickHouseTypeParser.Parse("Enum8('a' = 1, 'b' = 2)")  // ChEnum8([("a", 1), ("b", 2)])
ClickHouseTypeParser.Parse("Map(String, Array(UInt32))") // ChMap(ChString, ChArray(ChUInt32))
ClickHouseTypeParser.Parse("Nested(id UInt64, name String)")
    // ChNested([("id", ChUInt64), ("name", ChString)])
```

The parser handles arbitrary nesting depth, whitespace variations, and detailed error reporting with position information.

All types round-trip: `Parse(type.ToSql()) == type`.

## Column Type Overrides in Schema Builder

When automatic mapping isn't sufficient, override individual column types via `ColumnBuilder<T>`:

```csharp
new SchemaBuilder()
    .Table<Event>()
        .MergeTree()
        .OrderBy(e => e.Timestamp)
        .Column(e => e.EventType).LowCardinalityString().Table
        .Column(e => e.Amount).Decimal(18, 6).Table
        .Column(e => e.CreatedAt).DateTime64(3, "UTC").Table
        .Column(e => e.Status).Enum8<StatusEnum>().Table
        .Column(e => e.Tags).AsType(new ChArray(new ChString())).Table
    .Build("analytics");
```

Available column type methods:
- `AsType(ClickHouseType)` -- any type directly
- `LowCardinalityString()` -- `LowCardinality(String)`
- `FixedString(int n)` -- `FixedString(N)`
- `Decimal(int precision, int scale)` -- `Decimal(P, S)`
- `DateTime64(int precision, string? timezone)` -- `DateTime64(P, 'TZ')`
- `Enum8<TEnum>()` / `Enum16<TEnum>()` -- from C# enum
- `SimpleAggregateFunction(string, ClickHouseType[])` / `AggregateFunction(...)`
- `Nullable()` -- wraps current type in Nullable

## Gotchas

- **DateTime vs DateTime64 for TTL:** ClickHouse TTL columns must use `DateTime`, not `DateTime64`. The migration lock table uses `now()` instead of `now64(3)` for this reason.
- **Default decimal precision:** `decimal` maps to `Decimal(18, 4)` -- override with `.Decimal(p, s)` if you need different precision or scale.
- **IPAddress maps to IPv6:** The CLR `IPAddress` type maps to `IPv6` by default since it can represent both v4 and v6 addresses.
