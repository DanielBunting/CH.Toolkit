using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Types.Tests;

public class ClickHouseTypeRoundTripTests
{
    [Theory]
    [MemberData(nameof(AllClickHouseTypes.All), MemberType = typeof(AllClickHouseTypes))]
    public void Render_then_parse_returns_equal_type(ClickHouseType type)
    {
        var sql = type.ToSql();
        var parsed = ClickHouseTypeParser.Parse(sql);
        parsed.Should().Be(type, $"round-tripping {sql} should reconstruct the original");
    }

    [Theory]
    [MemberData(nameof(AllClickHouseTypes.All), MemberType = typeof(AllClickHouseTypes))]
    public void Render_is_idempotent(ClickHouseType type)
    {
        var first = type.ToSql();
        var second = ClickHouseTypeParser.Parse(first).ToSql();
        second.Should().Be(first);
    }
}
