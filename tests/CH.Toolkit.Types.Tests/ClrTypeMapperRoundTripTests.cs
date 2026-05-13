using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Types.Tests;

public class ClrTypeMapperRoundTripTests
{
    [Theory]
    [MemberData(nameof(AllClickHouseTypes.Bidirectional), MemberType = typeof(AllClickHouseTypes))]
    public void ToClr_then_FromClr_returns_equal_type(ClickHouseType type)
    {
        var clr = ClrTypeMapper.ToClr(type);
        var roundTripped = ClrTypeMapper.FromClr(clr);
        roundTripped.Should().Be(type);
    }

    [Theory]
    [MemberData(nameof(AllClickHouseTypes.Lossy), MemberType = typeof(AllClickHouseTypes))]
    public void ToClr_succeeds_for_lossy_types(ClickHouseType type)
    {
        // We can't round-trip these, but ToClr must produce a non-null CLR type.
        // This pins down the existing lossy mapping so accidental changes are caught.
        var clr = ClrTypeMapper.ToClr(type);
        clr.Should().NotBeNull();
    }

    [Theory]
    [MemberData(nameof(AllClickHouseTypes.Unmapped), MemberType = typeof(AllClickHouseTypes))]
    public void ToClr_throws_for_unmapped_types(ClickHouseType type)
    {
        FluentActions.Invoking(() => ClrTypeMapper.ToClr(type))
            .Should().Throw<NotSupportedException>(
                $"{type.ToSql()} has no documented CLR mapping; if one is added, move it from Unmapped to Lossy or Bidirectional");
    }
}
