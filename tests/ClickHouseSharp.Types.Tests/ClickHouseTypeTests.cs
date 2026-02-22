using ClickHouseSharp.Types;
using FluentAssertions;

namespace ClickHouseSharp.Types.Tests;

public class ClickHouseTypeTests
{
    [Theory]
    [InlineData(typeof(ChUInt8), "UInt8")]
    [InlineData(typeof(ChUInt16), "UInt16")]
    [InlineData(typeof(ChUInt32), "UInt32")]
    [InlineData(typeof(ChUInt64), "UInt64")]
    [InlineData(typeof(ChUInt128), "UInt128")]
    [InlineData(typeof(ChUInt256), "UInt256")]
    [InlineData(typeof(ChInt8), "Int8")]
    [InlineData(typeof(ChInt16), "Int16")]
    [InlineData(typeof(ChInt32), "Int32")]
    [InlineData(typeof(ChInt64), "Int64")]
    [InlineData(typeof(ChInt128), "Int128")]
    [InlineData(typeof(ChInt256), "Int256")]
    [InlineData(typeof(ChFloat32), "Float32")]
    [InlineData(typeof(ChFloat64), "Float64")]
    [InlineData(typeof(ChBool), "Bool")]
    [InlineData(typeof(ChString), "String")]
    [InlineData(typeof(ChUuid), "UUID")]
    [InlineData(typeof(ChDate), "Date")]
    [InlineData(typeof(ChDate32), "Date32")]
    [InlineData(typeof(ChIPv4), "IPv4")]
    [InlineData(typeof(ChIPv6), "IPv6")]
    [InlineData(typeof(ChPoint), "Point")]
    [InlineData(typeof(ChRing), "Ring")]
    [InlineData(typeof(ChPolygon), "Polygon")]
    [InlineData(typeof(ChMultiPolygon), "MultiPolygon")]
    public void Primitive_ToSql_ReturnsExpected(Type typeClass, string expected)
    {
        var instance = (ClickHouseType)Activator.CreateInstance(typeClass)!;
        instance.ToSql().Should().Be(expected);
    }

    [Fact]
    public void FixedString_ToSql() =>
        new ChFixedString(16).ToSql().Should().Be("FixedString(16)");

    [Fact]
    public void DateTime_NoTz_ToSql() =>
        new ChDateTime().ToSql().Should().Be("DateTime");

    [Fact]
    public void DateTime_WithTz_ToSql() =>
        new ChDateTime("UTC").ToSql().Should().Be("DateTime('UTC')");

    [Fact]
    public void DateTime64_NoTz_ToSql() =>
        new ChDateTime64(3).ToSql().Should().Be("DateTime64(3)");

    [Fact]
    public void DateTime64_WithTz_ToSql() =>
        new ChDateTime64(3, "America/New_York").ToSql().Should().Be("DateTime64(3, 'America/New_York')");

    [Fact]
    public void Decimal_ToSql() =>
        new ChDecimal(18, 4).ToSql().Should().Be("Decimal(18, 4)");

    [Fact]
    public void Nullable_ToSql() =>
        new ChNullable(new ChUInt32()).ToSql().Should().Be("Nullable(UInt32)");

    [Fact]
    public void Array_ToSql() =>
        new ChArray(new ChString()).ToSql().Should().Be("Array(String)");

    [Fact]
    public void Map_ToSql() =>
        new ChMap(new ChString(), new ChUInt64()).ToSql().Should().Be("Map(String, UInt64)");

    [Fact]
    public void Tuple_ToSql() =>
        new ChTuple([new ChString(), new ChInt32(), new ChFloat64()])
            .ToSql().Should().Be("Tuple(String, Int32, Float64)");

    [Fact]
    public void Enum8_ToSql() =>
        new ChEnum8([("a", 1), ("b", 2)])
            .ToSql().Should().Be("Enum8('a' = 1, 'b' = 2)");

    [Fact]
    public void Enum16_ToSql() =>
        new ChEnum16([("x", 100), ("y", 200)])
            .ToSql().Should().Be("Enum16('x' = 100, 'y' = 200)");

    [Fact]
    public void LowCardinality_ToSql() =>
        new ChLowCardinality(new ChString()).ToSql().Should().Be("LowCardinality(String)");

    [Fact]
    public void Nested_ToSql() =>
        new ChNested([("id", new ChUInt64()), ("name", new ChString())])
            .ToSql().Should().Be("Nested(id UInt64, name String)");

    [Fact]
    public void NestedCompound_ToSql() =>
        new ChNullable(new ChArray(new ChUInt32()))
            .ToSql().Should().Be("Nullable(Array(UInt32))");

    [Fact]
    public void Json_NoParams_ToSql() =>
        new ChJson().ToSql().Should().Be("JSON");

    [Fact]
    public void Json_WithMaxDynamicTypes_ToSql() =>
        new ChJson(MaxDynamicTypes: 8).ToSql().Should().Be("JSON(max_dynamic_types=8)");

    [Fact]
    public void Json_WithBothParams_ToSql() =>
        new ChJson(MaxDynamicTypes: 8, MaxDynamicPaths: 256).ToSql()
            .Should().Be("JSON(max_dynamic_types=8, max_dynamic_paths=256)");

    [Fact]
    public void RecordEquality_SameTypes_AreEqual()
    {
        ClickHouseType a = new ChNullable(new ChArray(new ChUInt32()));
        ClickHouseType b = new ChNullable(new ChArray(new ChUInt32()));
        a.Should().Be(b);
    }

    [Fact]
    public void RecordEquality_DifferentTypes_AreNotEqual()
    {
        ClickHouseType a = new ChNullable(new ChUInt32());
        ClickHouseType b = new ChNullable(new ChUInt64());
        a.Should().NotBe(b);
    }
}
