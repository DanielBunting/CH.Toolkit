using FluentAssertions;

namespace ClickHouseSharp.Sql.Tests;

public class IdentifierQuoterTests
{
    [Theory]
    [InlineData("id", "id")]
    [InlineData("my_table", "my_table")]
    [InlineData("Column1", "Column1")]
    public void SafeIdentifiers_NotQuoted(string input, string expected)
    {
        IdentifierQuoter.Quote(input).Should().Be(expected);
    }

    [Theory]
    [InlineData("table", "`table`")]
    [InlineData("select", "`select`")]
    [InlineData("ORDER", "`ORDER`")]
    [InlineData("default", "`default`")]
    public void ReservedWords_Quoted(string input, string expected)
    {
        IdentifierQuoter.Quote(input).Should().Be(expected);
    }

    [Theory]
    [InlineData("my-table", "`my-table`")]
    [InlineData("has space", "`has space`")]
    [InlineData("123start", "`123start`")]
    [InlineData("dot.name", "`dot.name`")]
    public void SpecialChars_Quoted(string input, string expected)
    {
        IdentifierQuoter.Quote(input).Should().Be(expected);
    }

    [Fact]
    public void EmbeddedBackticks_Escaped()
    {
        IdentifierQuoter.Quote("has`tick").Should().Be(@"`has\`tick`");
    }
}
