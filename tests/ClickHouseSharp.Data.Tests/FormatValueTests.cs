using FluentAssertions;
using Xunit;
using ClickHouseSharp.Data;

namespace ClickHouseSharp.Data.Tests;

public class FormatValueTests
{
    [Fact]
    public void Null_returns_null_string()
    {
        ClickHouseContext.FormatValue(null).Should().Be("NULL");
    }

    [Fact]
    public void String_is_quoted_and_escaped()
    {
        ClickHouseContext.FormatValue("hello").Should().Be("'hello'");
        ClickHouseContext.FormatValue("it's").Should().Be("'it\\'s'");
        ClickHouseContext.FormatValue("back\\slash").Should().Be("'back\\\\slash'");
    }

    [Fact]
    public void DateTime_formatted_with_milliseconds()
    {
        var dt = new DateTime(2024, 1, 15, 10, 30, 45, 123, DateTimeKind.Utc);
        ClickHouseContext.FormatValue(dt).Should().Be("'2024-01-15 10:30:45.123'");
    }

    [Fact]
    public void DateTimeOffset_formatted_with_milliseconds()
    {
        var dto = new DateTimeOffset(2024, 1, 15, 10, 30, 45, 456, TimeSpan.Zero);
        ClickHouseContext.FormatValue(dto).Should().Be("'2024-01-15 10:30:45.456'");
    }

    [Fact]
    public void DateOnly_formatted_correctly()
    {
        var d = new DateOnly(2024, 1, 15);
        ClickHouseContext.FormatValue(d).Should().Be("'2024-01-15'");
    }

    [Fact]
    public void Bool_maps_to_int()
    {
        ClickHouseContext.FormatValue(true).Should().Be("1");
        ClickHouseContext.FormatValue(false).Should().Be("0");
    }

    [Fact]
    public void Int_returns_string_representation()
    {
        ClickHouseContext.FormatValue(42).Should().Be("42");
        ClickHouseContext.FormatValue(0L).Should().Be("0");
    }

    [Fact]
    public void Double_uses_invariant_culture()
    {
        ClickHouseContext.FormatValue(3.14).Should().Be("3.14");
    }

    [Fact]
    public void Float_uses_invariant_culture()
    {
        ClickHouseContext.FormatValue(2.5f).Should().Be("2.5");
    }

    [Fact]
    public void Decimal_uses_invariant_culture()
    {
        ClickHouseContext.FormatValue(99.99m).Should().Be("99.99");
    }

    [Fact]
    public void Guid_formatted_as_quoted_string()
    {
        var guid = Guid.Parse("12345678-1234-1234-1234-123456789abc");
        ClickHouseContext.FormatValue(guid).Should().Be("'12345678-1234-1234-1234-123456789abc'");
    }

    [Fact]
    public void Enum_maps_to_integer()
    {
        ClickHouseContext.FormatValue(DayOfWeek.Wednesday).Should().Be("3");
    }

    [Fact]
    public void ByteArray_uses_unhex()
    {
        ClickHouseContext.FormatValue(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }).Should().Be("unhex('DEADBEEF')");
    }

    [Fact]
    public void Int_array_formatted_as_clickhouse_array()
    {
        ClickHouseContext.FormatValue(new object[] { 1, 2, 3 }).Should().Be("[1, 2, 3]");
    }

    [Fact]
    public void String_array_formatted_with_escaping()
    {
        ClickHouseContext.FormatValue(new object[] { "a", "it's" }).Should().Be("['a', 'it\\'s']");
    }

    [Fact]
    public void Empty_array_formatted()
    {
        ClickHouseContext.FormatValue(new object[] { }).Should().Be("[]");
    }
}
