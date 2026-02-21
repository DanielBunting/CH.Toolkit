using System.Net;
using ClickHouseSharp.Types;
using FluentAssertions;

namespace ClickHouseSharp.Types.Tests;

public class ClrTypeMapperTests
{
    [Theory]
    [InlineData(typeof(bool), "Bool")]
    [InlineData(typeof(byte), "UInt8")]
    [InlineData(typeof(sbyte), "Int8")]
    [InlineData(typeof(short), "Int16")]
    [InlineData(typeof(ushort), "UInt16")]
    [InlineData(typeof(int), "Int32")]
    [InlineData(typeof(uint), "UInt32")]
    [InlineData(typeof(long), "Int64")]
    [InlineData(typeof(ulong), "UInt64")]
    [InlineData(typeof(float), "Float32")]
    [InlineData(typeof(double), "Float64")]
    [InlineData(typeof(decimal), "Decimal(18, 4)")]
    [InlineData(typeof(string), "String")]
    [InlineData(typeof(DateTime), "DateTime")]
    [InlineData(typeof(DateTimeOffset), "DateTime64(3)")]
    [InlineData(typeof(DateOnly), "Date")]
    [InlineData(typeof(Guid), "UUID")]
    public void FromClr_PrimitiveTypes(Type clrType, string expectedSql)
    {
        ClrTypeMapper.FromClr(clrType).ToSql().Should().Be(expectedSql);
    }

    [Fact]
    public void FromClr_IPAddress() =>
        ClrTypeMapper.FromClr(typeof(IPAddress)).ToSql().Should().Be("IPv6");

    [Fact]
    public void FromClr_NullableValueType() =>
        ClrTypeMapper.FromClr(typeof(int?)).ToSql().Should().Be("Nullable(Int32)");

    [Fact]
    public void FromClr_Array() =>
        ClrTypeMapper.FromClr(typeof(int[])).ToSql().Should().Be("Array(Int32)");

    [Fact]
    public void FromClr_Dictionary() =>
        ClrTypeMapper.FromClr(typeof(Dictionary<string, long>)).ToSql()
            .Should().Be("Map(String, Int64)");

    [Fact]
    public void FromClr_NullableArray() =>
        ClrTypeMapper.FromClr(typeof(int?[])).ToSql()
            .Should().Be("Array(Nullable(Int32))");

    [Theory]
    [InlineData(typeof(bool))]
    [InlineData(typeof(byte))]
    [InlineData(typeof(int))]
    [InlineData(typeof(long))]
    [InlineData(typeof(float))]
    [InlineData(typeof(double))]
    [InlineData(typeof(string))]
    [InlineData(typeof(DateTime))]
    [InlineData(typeof(Guid))]
    public void ToClr_RoundTrips(Type clrType)
    {
        var chType = ClrTypeMapper.FromClr(clrType);
        ClrTypeMapper.ToClr(chType).Should().Be(clrType);
    }

    [Fact]
    public void ToClr_NullableString_ReturnsString()
    {
        // String is a reference type, Nullable wrapping returns string itself
        var chType = new ChNullable(new ChString());
        ClrTypeMapper.ToClr(chType).Should().Be(typeof(string));
    }

    [Fact]
    public void ToClr_NullableInt_ReturnsNullableInt()
    {
        var chType = new ChNullable(new ChInt32());
        ClrTypeMapper.ToClr(chType).Should().Be(typeof(int?));
    }

    [Fact]
    public void ToClr_LowCardinality_Unwraps() =>
        ClrTypeMapper.ToClr(new ChLowCardinality(new ChString())).Should().Be(typeof(string));

    [Fact]
    public void FromClr_UnsupportedType_Throws() =>
        FluentActions.Invoking(() => ClrTypeMapper.FromClr(typeof(object)))
            .Should().Throw<NotSupportedException>();
}
