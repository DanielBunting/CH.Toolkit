using CH.Toolkit.Types;

namespace CH.Toolkit.Types.Tests;

public static class AllClickHouseTypes
{
    public static IEnumerable<ClickHouseType> Enumerate()
    {
        // Unsigned integers
        yield return new ChUInt8();
        yield return new ChUInt16();
        yield return new ChUInt32();
        yield return new ChUInt64();
        yield return new ChUInt128();
        yield return new ChUInt256();

        // Signed integers
        yield return new ChInt8();
        yield return new ChInt16();
        yield return new ChInt32();
        yield return new ChInt64();
        yield return new ChInt128();
        yield return new ChInt256();

        // Floats
        yield return new ChFloat32();
        yield return new ChFloat64();

        // Bool
        yield return new ChBool();

        // Strings
        yield return new ChString();
        yield return new ChFixedString(16);

        // UUID
        yield return new ChUuid();

        // Dates
        yield return new ChDate();
        yield return new ChDate32();
        yield return new ChDateTime();
        yield return new ChDateTime("UTC");
        yield return new ChDateTime64(3);
        yield return new ChDateTime64(6, "Europe/London");

        // Decimal
        yield return new ChDecimal(18, 4);

        // Network
        yield return new ChIPv4();
        yield return new ChIPv6();

        // Geo
        yield return new ChPoint();
        yield return new ChRing();
        yield return new ChPolygon();
        yield return new ChMultiPolygon();

        // JSON
        yield return new ChJson();
        yield return new ChJson(MaxDynamicTypes: 8);
        yield return new ChJson(MaxDynamicTypes: 8, MaxDynamicPaths: 256);

        // Compound
        yield return new ChNullable(new ChInt32());
        yield return new ChNullable(new ChString());
        yield return new ChArray(new ChString());
        yield return new ChArray(new ChNullable(new ChInt32()));
        yield return new ChMap(new ChString(), new ChUInt64());
        yield return new ChMap(new ChString(), new ChArray(new ChUInt32()));
        yield return new ChTuple([new ChString(), new ChUuid()]);
        yield return new ChTuple([new ChString(), new ChInt32(), new ChFloat64()]);
        yield return new ChEnum8([("a", 1), ("b", 2)]);
        yield return new ChEnum8([("neg", -1), ("pos", 1)]);
        yield return new ChEnum16([("x", 100), ("y", 200)]);
        yield return new ChLowCardinality(new ChString());
        yield return new ChLowCardinality(new ChNullable(new ChString()));
        yield return new ChNested([("id", new ChUInt64()), ("name", new ChString())]);

        // Aggregate functions. Function names with parameters (e.g.
        // "quantilesTDigest(0.5, 0.9)") are intentionally omitted: the parser only accepts
        // bare identifiers as the function name, so those forms can't round-trip today.
        yield return new ChSimpleAggregateFunction("sum", [new ChUInt64()]);
        yield return new ChAggregateFunction("uniq", [new ChString()]);
    }

    public static TheoryData<ClickHouseType> All
    {
        get
        {
            var data = new TheoryData<ClickHouseType>();
            foreach (var t in Enumerate()) data.Add(t);
            return data;
        }
    }

    /// <summary>
    /// Variants for which <c>FromClr(ToClr(t)) == t</c>. ToClr is bidirectional only for types
    /// with a unique CLR equivalent — enums collapse to sbyte/short, FixedString collapses to
    /// string, Date32 collapses to DateOnly (same as Date), LowCardinality unwraps, etc.
    /// </summary>
    public static TheoryData<ClickHouseType> Bidirectional
    {
        get
        {
            var data = new TheoryData<ClickHouseType>();
            foreach (var t in Enumerate())
                if (IsBidirectional(t)) data.Add(t);
            return data;
        }
    }

    /// <summary>
    /// Variants for which <see cref="ClrTypeMapper.ToClr"/> succeeds but the CLR result cannot
    /// faithfully reconstruct the original (lossy). These get a dedicated test that pins down
    /// the expected lossy mapping.
    /// </summary>
    public static TheoryData<ClickHouseType> Lossy
    {
        get
        {
            var data = new TheoryData<ClickHouseType>();
            foreach (var t in Enumerate())
                if (HasClrMapping(t) && !IsBidirectional(t)) data.Add(t);
            return data;
        }
    }

    /// <summary>
    /// Variants for which <see cref="ClrTypeMapper.ToClr"/> throws (no CLR equivalent).
    /// </summary>
    public static TheoryData<ClickHouseType> Unmapped
    {
        get
        {
            var data = new TheoryData<ClickHouseType>();
            foreach (var t in Enumerate())
                if (!HasClrMapping(t)) data.Add(t);
            return data;
        }
    }

    /// <summary>
    /// Variants safe to include as a column in a single CREATE TABLE for the introspection
    /// round-trip. Excludes ChNested (CH flattens to <c>name.field</c> Array columns) and
    /// types that ClickHouse normalizes on read in a way that breaks structural equality.
    /// </summary>
    public static TheoryData<ClickHouseType> IntegrationSafe
    {
        get
        {
            var data = new TheoryData<ClickHouseType>();
            foreach (var t in Enumerate())
                if (IsIntegrationSafe(t)) data.Add(t);
            return data;
        }
    }

    private static bool IsBidirectional(ClickHouseType t) => t switch
    {
        ChBool or ChUInt8 or ChInt8 or ChUInt16 or ChInt16 or ChUInt32 or ChInt32
            or ChUInt64 or ChInt64 or ChFloat32 or ChFloat64 or ChString or ChUuid => true,
        // ChDecimal: FromClr(decimal) returns Decimal(18, 4) — only that exact precision/scale
        // is bidirectional.
        ChDecimal d when d.Precision == 18 && d.Scale == 4 => true,
        // ChDateTime with no timezone is bidirectional (FromClr(DateTime) → ChDateTime()).
        ChDateTime dt when dt.TimeZone is null => true,
        // ChDateTime64(3) with no timezone (FromClr(DateTimeOffset) → ChDateTime64(3)).
        ChDateTime64 dt when dt.Precision == 3 && dt.TimeZone is null => true,
        // ChDate is bidirectional; ChDate32 collapses to DateOnly so FromClr returns ChDate (lossy).
        ChDate => true,
        // Nullable<T> round-trips for value types; for reference types, FromClr(string) returns
        // ChString (not ChNullable(ChString)), so reference-wrapped nullables are lossy.
        ChNullable n => IsBidirectional(n.Inner) && ClrTypeMapper.ToClr(n.Inner).IsValueType,
        ChArray a => IsBidirectional(a.Element),
        ChMap m => IsBidirectional(m.Key) && IsBidirectional(m.Value),
        _ => false
    };

    private static bool HasClrMapping(ClickHouseType t)
    {
        try { _ = ClrTypeMapper.ToClr(t); return true; }
        catch (NotSupportedException) { return false; }
    }

    private static bool IsIntegrationSafe(ClickHouseType t) => t switch
    {
        // Nested flattens into "name.field" Array columns on read.
        ChNested => false,
        // JSON is experimental in CH 25.3 and may not be enabled by default in the test container.
        ChJson => false,
        // AggregateFunction state columns require an AggregatingMergeTree engine to actually work;
        // and quantilesTDigest's function-name-with-args form isn't necessarily round-trip stable
        // through system.columns.type — skip the exotic one. The plain `uniq` form is safe.
        ChAggregateFunction agg when agg.FunctionName.Contains('(') => false,
        _ => true
    };
}
