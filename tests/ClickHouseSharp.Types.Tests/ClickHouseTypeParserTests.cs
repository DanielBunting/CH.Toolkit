using ClickHouseSharp.Types;
using FluentAssertions;

namespace ClickHouseSharp.Types.Tests;

public class ClickHouseTypeParserTests
{
    [Theory]
    [InlineData("UInt8")]
    [InlineData("UInt16")]
    [InlineData("UInt32")]
    [InlineData("UInt64")]
    [InlineData("Int8")]
    [InlineData("Int16")]
    [InlineData("Int32")]
    [InlineData("Int64")]
    [InlineData("Float32")]
    [InlineData("Float64")]
    [InlineData("Bool")]
    [InlineData("String")]
    [InlineData("UUID")]
    [InlineData("Date")]
    [InlineData("Date32")]
    [InlineData("DateTime")]
    [InlineData("IPv4")]
    [InlineData("IPv6")]
    [InlineData("Point")]
    [InlineData("Ring")]
    [InlineData("Polygon")]
    [InlineData("MultiPolygon")]
    [InlineData("JSON")]
    public void Parse_Primitive_RoundTrips(string typeString)
    {
        var parsed = ClickHouseTypeParser.Parse(typeString);
        parsed.ToSql().Should().Be(typeString);
    }

    [Fact]
    public void Parse_FixedString() =>
        ClickHouseTypeParser.Parse("FixedString(16)").Should().Be(new ChFixedString(16));

    [Fact]
    public void Parse_DateTime_WithTimezone() =>
        ClickHouseTypeParser.Parse("DateTime('UTC')").Should().Be(new ChDateTime("UTC"));

    [Fact]
    public void Parse_DateTime64() =>
        ClickHouseTypeParser.Parse("DateTime64(3)").Should().Be(new ChDateTime64(3));

    [Fact]
    public void Parse_DateTime64_WithTimezone() =>
        ClickHouseTypeParser.Parse("DateTime64(3, 'America/New_York')")
            .Should().Be(new ChDateTime64(3, "America/New_York"));

    [Fact]
    public void Parse_Decimal() =>
        ClickHouseTypeParser.Parse("Decimal(18, 4)").Should().Be(new ChDecimal(18, 4));

    [Fact]
    public void Parse_Nullable() =>
        ClickHouseTypeParser.Parse("Nullable(UInt32)").Should().Be(new ChNullable(new ChUInt32()));

    [Fact]
    public void Parse_Array() =>
        ClickHouseTypeParser.Parse("Array(String)").Should().Be(new ChArray(new ChString()));

    [Fact]
    public void Parse_Map() =>
        ClickHouseTypeParser.Parse("Map(String, UInt64)")
            .Should().Be(new ChMap(new ChString(), new ChUInt64()));

    [Fact]
    public void Parse_Tuple() =>
        ClickHouseTypeParser.Parse("Tuple(String, Int32, Float64)")
            .Should().Be(new ChTuple([new ChString(), new ChInt32(), new ChFloat64()]));

    [Fact]
    public void Parse_Enum8() =>
        ClickHouseTypeParser.Parse("Enum8('a' = 1, 'b' = 2)")
            .Should().Be(new ChEnum8([("a", 1), ("b", 2)]));

    [Fact]
    public void Parse_Enum16() =>
        ClickHouseTypeParser.Parse("Enum16('x' = 100, 'y' = 200)")
            .Should().Be(new ChEnum16([("x", 100), ("y", 200)]));

    [Fact]
    public void Parse_LowCardinality() =>
        ClickHouseTypeParser.Parse("LowCardinality(String)")
            .Should().Be(new ChLowCardinality(new ChString()));

    [Fact]
    public void Parse_Nested() =>
        ClickHouseTypeParser.Parse("Nested(id UInt64, name String)")
            .Should().Be(new ChNested([("id", new ChUInt64()), ("name", new ChString())]));

    [Fact]
    public void Parse_DeepNesting() =>
        ClickHouseTypeParser.Parse("Nullable(Array(UInt32))")
            .Should().Be(new ChNullable(new ChArray(new ChUInt32())));

    [Fact]
    public void Parse_MapOfArrays() =>
        ClickHouseTypeParser.Parse("Map(String, Array(UInt32))")
            .Should().Be(new ChMap(new ChString(), new ChArray(new ChUInt32())));

    [Theory]
    [InlineData("Nullable(UInt32)")]
    [InlineData("Array(Nullable(String))")]
    [InlineData("Map(String, Array(UInt64))")]
    [InlineData("LowCardinality(String)")]
    [InlineData("DateTime64(3, 'UTC')")]
    [InlineData("Decimal(18, 4)")]
    [InlineData("FixedString(32)")]
    public void Parse_RoundTrip(string typeString)
    {
        var parsed = ClickHouseTypeParser.Parse(typeString);
        var sql = parsed.ToSql();
        var reparsed = ClickHouseTypeParser.Parse(sql);
        reparsed.Should().Be(parsed);
    }

    [Fact]
    public void Parse_Enum8_NegativeValues() =>
        ClickHouseTypeParser.Parse("Enum8('neg' = -1, 'pos' = 1)")
            .Should().Be(new ChEnum8([("neg", -1), ("pos", 1)]));

    [Fact]
    public void Parse_Json_Simple() =>
        ClickHouseTypeParser.Parse("JSON").Should().Be(new ChJson());

    [Fact]
    public void Parse_Json_WithMaxDynamicTypes() =>
        ClickHouseTypeParser.Parse("JSON(max_dynamic_types=8)")
            .Should().Be(new ChJson(MaxDynamicTypes: 8));

    [Fact]
    public void Parse_Json_WithBothParams() =>
        ClickHouseTypeParser.Parse("JSON(max_dynamic_types=8, max_dynamic_paths=256)")
            .Should().Be(new ChJson(MaxDynamicTypes: 8, MaxDynamicPaths: 256));

    [Theory]
    [InlineData("JSON")]
    [InlineData("JSON(max_dynamic_types=8)")]
    [InlineData("JSON(max_dynamic_types=8, max_dynamic_paths=256)")]
    [InlineData("Point")]
    [InlineData("Ring")]
    [InlineData("Polygon")]
    [InlineData("MultiPolygon")]
    public void Parse_NewTypes_RoundTrip(string typeString)
    {
        var parsed = ClickHouseTypeParser.Parse(typeString);
        var sql = parsed.ToSql();
        var reparsed = ClickHouseTypeParser.Parse(sql);
        reparsed.Should().Be(parsed);
    }
}
