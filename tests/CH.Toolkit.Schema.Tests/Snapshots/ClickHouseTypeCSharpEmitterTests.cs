using CH.Toolkit.Schema.Snapshots;
using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Schema.Tests.Snapshots;

public class ClickHouseTypeCSharpEmitterTests
{
    public static IEnumerable<object[]> AllSupportedTypes()
    {
        // Primitives
        yield return new object[] { new ChUInt8(), "new ChUInt8()" };
        yield return new object[] { new ChUInt64(), "new ChUInt64()" };
        yield return new object[] { new ChInt32(), "new ChInt32()" };
        yield return new object[] { new ChFloat64(), "new ChFloat64()" };
        yield return new object[] { new ChBool(), "new ChBool()" };
        yield return new object[] { new ChString(), "new ChString()" };
        yield return new object[] { new ChUuid(), "new ChUuid()" };
        yield return new object[] { new ChDate(), "new ChDate()" };
        yield return new object[] { new ChIPv4(), "new ChIPv4()" };
        yield return new object[] { new ChPoint(), "new ChPoint()" };

        // Parameterised primitives
        yield return new object[] { new ChFixedString(16), "new ChFixedString(16)" };
        yield return new object[] { new ChDateTime(), "new ChDateTime()" };
        yield return new object[] { new ChDateTime("UTC"), "new ChDateTime(\"UTC\")" };
        yield return new object[] { new ChDateTime64(3), "new ChDateTime64(3)" };
        yield return new object[] { new ChDateTime64(6, "Europe/London"), "new ChDateTime64(6, \"Europe/London\")" };
        yield return new object[] { new ChDecimal(18, 4), "new ChDecimal(18, 4)" };
        yield return new object[] { new ChJson(), "new ChJson()" };
        yield return new object[] { new ChJson(MaxDynamicTypes: 32), "new ChJson(maxDynamicTypes: 32)" };
        yield return new object[] { new ChJson(MaxDynamicPaths: 100), "new ChJson(maxDynamicPaths: 100)" };
        yield return new object[] { new ChJson(8, 16), "new ChJson(maxDynamicTypes: 8, maxDynamicPaths: 16)" };

        // Compound
        yield return new object[] { new ChNullable(new ChString()), "new ChNullable(new ChString())" };
        yield return new object[] { new ChArray(new ChInt32()), "new ChArray(new ChInt32())" };
        yield return new object[] { new ChLowCardinality(new ChString()), "new ChLowCardinality(new ChString())" };
        yield return new object[] { new ChMap(new ChString(), new ChUInt64()), "new ChMap(new ChString(), new ChUInt64())" };

        // Tuples / nested
        yield return new object[]
        {
            new ChTuple(new ClickHouseType[] { new ChString(), new ChInt32() }),
            "new ChTuple(new ClickHouseType[] { new ChString(), new ChInt32() })"
        };
        yield return new object[]
        {
            new ChNested(new (string, ClickHouseType)[] { ("name", new ChString()), ("age", new ChUInt8()) }),
            "new ChNested(new (string, ClickHouseType)[] { (\"name\", new ChString()), (\"age\", new ChUInt8()) })"
        };

        // Enums
        yield return new object[]
        {
            new ChEnum8(new (string, sbyte)[] { ("active", 1), ("inactive", 2) }),
            "new ChEnum8(new (string, sbyte)[] { (\"active\", (sbyte)1), (\"inactive\", (sbyte)2) })"
        };
        yield return new object[]
        {
            new ChEnum16(new (string, short)[] { ("x", 100) }),
            "new ChEnum16(new (string, short)[] { (\"x\", (short)100) })"
        };

        // Aggregate functions
        yield return new object[]
        {
            new ChSimpleAggregateFunction("sum", new ClickHouseType[] { new ChUInt64() }),
            "new ChSimpleAggregateFunction(\"sum\", new ClickHouseType[] { new ChUInt64() })"
        };
        yield return new object[]
        {
            new ChAggregateFunction("uniq", new ClickHouseType[] { new ChString() }),
            "new ChAggregateFunction(\"uniq\", new ClickHouseType[] { new ChString() })"
        };

        // Phase 6 gap-fill: remaining primitive numeric types
        yield return new object[] { new ChUInt16(), "new ChUInt16()" };
        yield return new object[] { new ChUInt32(), "new ChUInt32()" };
        yield return new object[] { new ChUInt128(), "new ChUInt128()" };
        yield return new object[] { new ChUInt256(), "new ChUInt256()" };
        yield return new object[] { new ChInt8(), "new ChInt8()" };
        yield return new object[] { new ChInt16(), "new ChInt16()" };
        yield return new object[] { new ChInt64(), "new ChInt64()" };
        yield return new object[] { new ChInt128(), "new ChInt128()" };
        yield return new object[] { new ChInt256(), "new ChInt256()" };
        yield return new object[] { new ChFloat32(), "new ChFloat32()" };

        // Phase 6 gap-fill: date/network/geo primitives
        yield return new object[] { new ChDate32(), "new ChDate32()" };
        yield return new object[] { new ChIPv6(), "new ChIPv6()" };
        yield return new object[] { new ChRing(), "new ChRing()" };
        yield return new object[] { new ChPolygon(), "new ChPolygon()" };
        yield return new object[] { new ChMultiPolygon(), "new ChMultiPolygon()" };

        // Phase 6 gap-fill: deeply-nested composition exercises every combinator
        yield return new object[]
        {
            new ChNullable(new ChArray(new ChMap(new ChLowCardinality(new ChString()), new ChUInt64()))),
            "new ChNullable(new ChArray(new ChMap(new ChLowCardinality(new ChString()), new ChUInt64())))"
        };
    }

    [Theory]
    [MemberData(nameof(AllSupportedTypes))]
    public void Emit_ProducesExpectedExpression(ClickHouseType type, string expected)
    {
        var emitted = ClickHouseTypeCSharpEmitter.Emit(type);

        emitted.Should().Be(expected);
    }

    [Fact]
    public void EmitString_EscapesSpecialCharacters()
    {
        ClickHouseTypeCSharpEmitter.EmitString("a\"b\\c\nd").Should().Be("\"a\\\"b\\\\c\\nd\"");
    }

    [Fact]
    public void EmitString_PlainAscii_IsLeftIntact()
    {
        ClickHouseTypeCSharpEmitter.EmitString("hello world").Should().Be("\"hello world\"");
    }
}
