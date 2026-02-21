using ClickHouseSharp.Types;
using FluentAssertions;

namespace ClickHouseSharp.Types.Tests;

public class AggregateTypeTests
{
    [Fact]
    public void SimpleAggregateFunction_ToSql()
    {
        var type = new ChSimpleAggregateFunction("sum", [new ChInt64()]);
        type.ToSql().Should().Be("SimpleAggregateFunction(sum, Int64)");
    }

    [Fact]
    public void AggregateFunction_ToSql()
    {
        var type = new ChAggregateFunction("uniq", [new ChString()]);
        type.ToSql().Should().Be("AggregateFunction(uniq, String)");
    }

    [Fact]
    public void SimpleAggregateFunction_MultipleArgs_ToSql()
    {
        var type = new ChSimpleAggregateFunction("argMax", [new ChString(), new ChDateTime()]);
        type.ToSql().Should().Be("SimpleAggregateFunction(argMax, String, DateTime)");
    }

    [Fact]
    public void AggregateFunction_MultipleArgs_ToSql()
    {
        var type = new ChAggregateFunction("quantile", [new ChFloat64()]);
        type.ToSql().Should().Be("AggregateFunction(quantile, Float64)");
    }

    // Parser round-trip tests
    [Fact]
    public void Parse_SimpleAggregateFunction_RoundTrips()
    {
        var parsed = ClickHouseTypeParser.Parse("SimpleAggregateFunction(sum, Int64)");
        parsed.Should().Be(new ChSimpleAggregateFunction("sum", [new ChInt64()]));
        parsed.ToSql().Should().Be("SimpleAggregateFunction(sum, Int64)");
    }

    [Fact]
    public void Parse_AggregateFunction_RoundTrips()
    {
        var parsed = ClickHouseTypeParser.Parse("AggregateFunction(uniq, String)");
        parsed.Should().Be(new ChAggregateFunction("uniq", [new ChString()]));
        parsed.ToSql().Should().Be("AggregateFunction(uniq, String)");
    }

    [Fact]
    public void Parse_SimpleAggregateFunction_MultipleArgs()
    {
        var parsed = ClickHouseTypeParser.Parse("SimpleAggregateFunction(argMax, String, DateTime)");
        parsed.Should().Be(new ChSimpleAggregateFunction("argMax", [new ChString(), new ChDateTime()]));
    }

    [Fact]
    public void Parse_AggregateFunction_ComplexArgType()
    {
        var parsed = ClickHouseTypeParser.Parse("AggregateFunction(sum, Nullable(Float64))");
        parsed.Should().Be(new ChAggregateFunction("sum", [new ChNullable(new ChFloat64())]));
    }

    // CLR mapping tests
    [Fact]
    public void ClrMapping_SimpleAggregateFunction_ReturnsFirstArgType()
    {
        var type = new ChSimpleAggregateFunction("sum", [new ChInt64()]);
        ClrTypeMapper.ToClr(type).Should().Be(typeof(long));
    }

    [Fact]
    public void ClrMapping_SimpleAggregateFunction_String()
    {
        var type = new ChSimpleAggregateFunction("any", [new ChString()]);
        ClrTypeMapper.ToClr(type).Should().Be(typeof(string));
    }

    [Fact]
    public void ClrMapping_AggregateFunction_ReturnsByteArray()
    {
        var type = new ChAggregateFunction("uniq", [new ChString()]);
        ClrTypeMapper.ToClr(type).Should().Be(typeof(byte[]));
    }

    // Equality tests
    [Fact]
    public void SimpleAggregateFunction_Equality()
    {
        var a = new ChSimpleAggregateFunction("sum", [new ChInt64()]);
        var b = new ChSimpleAggregateFunction("sum", [new ChInt64()]);
        a.Should().Be(b);
        a.GetHashCode().Should().Be(b.GetHashCode());
    }

    [Fact]
    public void SimpleAggregateFunction_Inequality_DifferentFunction()
    {
        var a = new ChSimpleAggregateFunction("sum", [new ChInt64()]);
        var b = new ChSimpleAggregateFunction("avg", [new ChInt64()]);
        a.Should().NotBe(b);
    }

    [Fact]
    public void AggregateFunction_Equality()
    {
        var a = new ChAggregateFunction("uniq", [new ChString()]);
        var b = new ChAggregateFunction("uniq", [new ChString()]);
        a.Should().Be(b);
        a.GetHashCode().Should().Be(b.GetHashCode());
    }
}
