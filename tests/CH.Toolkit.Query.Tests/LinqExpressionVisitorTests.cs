using FluentAssertions;
using CH.Toolkit.Query;
using ChQuery = CH.Toolkit.Query.Query;

namespace CH.Toolkit.Query.Tests;

/// <summary>
/// Matrix-style coverage for <c>ClickHouseExpressionVisitor</c>. Existing LinqQueryTests
/// covers the common SELECT/WHERE shapes one-at-a-time; this file uses Theory data to
/// hit every binary/string/datetime/math/conditional/null path, plus the negative cases
/// where unsupported LINQ should throw NotSupportedException rather than render garbage SQL.
/// </summary>
public sealed class LinqExpressionVisitorTests
{
    public class Event
    {
        public int EventId { get; set; }
        public string EventName { get; set; } = "";
        public int UserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public double Amount { get; set; }
        public string? OptionalNote { get; set; }
    }

    // --- Binary operators ---

    public static IEnumerable<object[]> BinaryOperators => new[]
    {
        new object[] { (System.Linq.Expressions.Expression<Func<Event, bool>>)(e => e.UserId == 1), "=" },
        new object[] { (System.Linq.Expressions.Expression<Func<Event, bool>>)(e => e.UserId != 1), "!=" },
        new object[] { (System.Linq.Expressions.Expression<Func<Event, bool>>)(e => e.UserId > 1), ">" },
        new object[] { (System.Linq.Expressions.Expression<Func<Event, bool>>)(e => e.UserId >= 1), ">=" },
        new object[] { (System.Linq.Expressions.Expression<Func<Event, bool>>)(e => e.UserId < 1), "<" },
        new object[] { (System.Linq.Expressions.Expression<Func<Event, bool>>)(e => e.UserId <= 1), "<=" },
        new object[] { (System.Linq.Expressions.Expression<Func<Event, bool>>)(e => e.UserId == 1 && e.UserId == 2), "AND" },
        new object[] { (System.Linq.Expressions.Expression<Func<Event, bool>>)(e => e.UserId == 1 || e.UserId == 2), "OR" },
    };

    [Theory]
    [MemberData(nameof(BinaryOperators))]
    public void Binary_ComparisonAndLogical_RenderExpectedOperator(
        System.Linq.Expressions.Expression<Func<Event, bool>> predicate, string expectedOperator)
    {
        var sql = ChQuery.From<Event>().Where(predicate).ToSql();
        sql.Should().Contain(expectedOperator);
    }

    [Theory]
    [InlineData("+", 1, 2)]
    [InlineData("-", 5, 1)]
    [InlineData("*", 2, 3)]
    [InlineData("/", 8, 2)]
    [InlineData("%", 7, 3)]
    public void Binary_Arithmetic_RenderExpectedOperator(string op, int lhs, int rhs)
    {
        var sql = op switch
        {
            "+" => ChQuery.From<Event>().Where(e => e.UserId + lhs == rhs).ToSql(),
            "-" => ChQuery.From<Event>().Where(e => e.UserId - lhs == rhs).ToSql(),
            "*" => ChQuery.From<Event>().Where(e => e.UserId * lhs == rhs).ToSql(),
            "/" => ChQuery.From<Event>().Where(e => e.UserId / lhs == rhs).ToSql(),
            "%" => ChQuery.From<Event>().Where(e => e.UserId % lhs == rhs).ToSql(),
            _ => throw new ArgumentException($"unexpected op {op}")
        };
        sql.Should().Contain(op);
    }

    // --- Null comparisons rewrite to isNull / isNotNull ---

    [Fact]
    public void EqualNull_RewritesToIsNull()
    {
        var sql = ChQuery.From<Event>().Where(e => e.OptionalNote == null).ToSql();
        sql.Should().Contain("isNull(optional_note)");
    }

    [Fact]
    public void NotEqualNull_RewritesToIsNotNull()
    {
        var sql = ChQuery.From<Event>().Where(e => e.OptionalNote != null).ToSql();
        sql.Should().Contain("isNotNull(optional_note)");
    }

    // --- String methods ---

    [Theory]
    [InlineData(nameof(string.ToLower), "lower(event_name)")]
    [InlineData(nameof(string.ToUpper), "upper(event_name)")]
    [InlineData(nameof(string.Trim), "trimBoth(event_name)")]
    [InlineData(nameof(string.TrimStart), "trimLeft(event_name)")]
    [InlineData(nameof(string.TrimEnd), "trimRight(event_name)")]
    public void StringMethod_NoArg_RendersExpectedFunction(string method, string expected)
    {
        var sql = method switch
        {
            "ToLower" => ChQuery.From<Event>().Where(e => e.EventName.ToLower() == "x").ToSql(),
            "ToUpper" => ChQuery.From<Event>().Where(e => e.EventName.ToUpper() == "x").ToSql(),
            "Trim" => ChQuery.From<Event>().Where(e => e.EventName.Trim() == "x").ToSql(),
            "TrimStart" => ChQuery.From<Event>().Where(e => e.EventName.TrimStart() == "x").ToSql(),
            "TrimEnd" => ChQuery.From<Event>().Where(e => e.EventName.TrimEnd() == "x").ToSql(),
            _ => throw new ArgumentException(method),
        };
        sql.Should().Contain(expected);
    }

    [Fact]
    public void StringMethod_StartsWith_RendersLikePrefixPattern()
    {
        var sql = ChQuery.From<Event>().Where(e => e.EventName.StartsWith("click")).ToSql();
        sql.Should().Contain("LIKE");
        sql.Should().Contain("'click%'");
    }

    [Fact]
    public void StringMethod_EndsWith_RendersLikeSuffixPattern()
    {
        var sql = ChQuery.From<Event>().Where(e => e.EventName.EndsWith("_v2")).ToSql();
        sql.Should().Contain("LIKE");
        sql.Should().Contain("'%_v2'");
    }

    [Fact]
    public void StringMethod_Contains_RendersLikeContainsPattern()
    {
        var sql = ChQuery.From<Event>().Where(e => e.EventName.Contains("page")).ToSql();
        sql.Should().Contain("LIKE");
        sql.Should().Contain("'%page%'");
    }

    [Fact]
    public void StringProperty_Length_RendersLengthFunction()
    {
        var sql = ChQuery.From<Event>().Where(e => e.EventName.Length > 5).ToSql();
        sql.Should().Contain("length(event_name)");
    }

    // --- DateTime properties ---

    [Theory]
    [InlineData("Year", "toYear")]
    [InlineData("Month", "toMonth")]
    [InlineData("Day", "toDayOfMonth")]
    [InlineData("Hour", "toHour")]
    [InlineData("Minute", "toMinute")]
    [InlineData("Second", "toSecond")]
    [InlineData("DayOfWeek", "toDayOfWeek")]
    [InlineData("DayOfYear", "toDayOfYear")]
    public void DateTime_PartProperty_RendersExpectedToFunction(string memberName, string expectedFn)
    {
        var sql = memberName switch
        {
            "Year" => ChQuery.From<Event>().Where(e => e.CreatedAt.Year == 2024).ToSql(),
            "Month" => ChQuery.From<Event>().Where(e => e.CreatedAt.Month == 1).ToSql(),
            "Day" => ChQuery.From<Event>().Where(e => e.CreatedAt.Day == 1).ToSql(),
            "Hour" => ChQuery.From<Event>().Where(e => e.CreatedAt.Hour == 0).ToSql(),
            "Minute" => ChQuery.From<Event>().Where(e => e.CreatedAt.Minute == 0).ToSql(),
            "Second" => ChQuery.From<Event>().Where(e => e.CreatedAt.Second == 0).ToSql(),
            "DayOfWeek" => ChQuery.From<Event>().Where(e => (int)e.CreatedAt.DayOfWeek == 1).ToSql(),
            "DayOfYear" => ChQuery.From<Event>().Where(e => e.CreatedAt.DayOfYear == 1).ToSql(),
            _ => throw new ArgumentException(memberName),
        };
        sql.Should().Contain($"{expectedFn}(created_at)");
    }

    [Fact]
    public void DateTime_DateProperty_RendersToDate()
    {
        var sql = ChQuery.From<Event>().Where(e => e.CreatedAt.Date == DateTime.Today).ToSql();
        sql.Should().Contain("toDate(created_at)");
    }

    // --- DateTime instance methods ---

    [Theory]
    [InlineData("AddDays", "addDays")]
    [InlineData("AddHours", "addHours")]
    [InlineData("AddMinutes", "addMinutes")]
    [InlineData("AddSeconds", "addSeconds")]
    [InlineData("AddMonths", "addMonths")]
    [InlineData("AddYears", "addYears")]
    public void DateTime_AddMethod_RendersExpectedFunction(string method, string expectedFn)
    {
        var sql = method switch
        {
            "AddDays" => ChQuery.From<Event>().Select(e => e.CreatedAt.AddDays(1)).ToSql(),
            "AddHours" => ChQuery.From<Event>().Select(e => e.CreatedAt.AddHours(1)).ToSql(),
            "AddMinutes" => ChQuery.From<Event>().Select(e => e.CreatedAt.AddMinutes(1)).ToSql(),
            "AddSeconds" => ChQuery.From<Event>().Select(e => e.CreatedAt.AddSeconds(1)).ToSql(),
            "AddMonths" => ChQuery.From<Event>().Select(e => e.CreatedAt.AddMonths(1)).ToSql(),
            "AddYears" => ChQuery.From<Event>().Select(e => e.CreatedAt.AddYears(1)).ToSql(),
            _ => throw new ArgumentException(method),
        };
        sql.Should().Contain($"{expectedFn}(created_at,");
    }

    // --- Math methods ---

    [Theory]
    [InlineData("Abs", "abs")]
    [InlineData("Sqrt", "sqrt")]
    [InlineData("Log", "log")]
    [InlineData("Log2", "log2")]
    [InlineData("Log10", "log10")]
    [InlineData("Exp", "exp")]
    [InlineData("Floor", "floor")]
    [InlineData("Ceiling", "ceil")]
    public void Math_SingleArg_RendersExpectedFunction(string method, string expectedFn)
    {
        var sql = method switch
        {
            "Abs" => ChQuery.From<Event>().Select(e => Math.Abs(e.Amount)).ToSql(),
            "Sqrt" => ChQuery.From<Event>().Select(e => Math.Sqrt(e.Amount)).ToSql(),
            "Log" => ChQuery.From<Event>().Select(e => Math.Log(e.Amount)).ToSql(),
            "Log2" => ChQuery.From<Event>().Select(e => Math.Log2(e.Amount)).ToSql(),
            "Log10" => ChQuery.From<Event>().Select(e => Math.Log10(e.Amount)).ToSql(),
            "Exp" => ChQuery.From<Event>().Select(e => Math.Exp(e.Amount)).ToSql(),
            "Floor" => ChQuery.From<Event>().Select(e => Math.Floor(e.Amount)).ToSql(),
            "Ceiling" => ChQuery.From<Event>().Select(e => Math.Ceiling(e.Amount)).ToSql(),
            _ => throw new ArgumentException(method),
        };
        sql.Should().Contain($"{expectedFn}(amount)");
    }

    [Fact]
    public void Math_Pow_RendersPowTwoArgs()
    {
        var sql = ChQuery.From<Event>().Select(e => Math.Pow(e.Amount, 2)).ToSql();
        sql.Should().Contain("pow(amount,");
    }

    [Fact]
    public void Math_Max_RendersGreatest()
    {
        var sql = ChQuery.From<Event>().Select(e => Math.Max(e.UserId, 5)).ToSql();
        sql.Should().Contain("greatest(user_id,");
    }

    [Fact]
    public void Math_Min_RendersLeast()
    {
        var sql = ChQuery.From<Event>().Select(e => Math.Min(e.UserId, 5)).ToSql();
        sql.Should().Contain("least(user_id,");
    }

    // --- Conditional, unary ---

    [Fact]
    public void Conditional_TernaryOperator_RendersIfFunction()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => e.UserId > 0 ? "yes" : "no")
            .ToSql();
        sql.Should().Contain("if(");
    }

    [Fact]
    public void Unary_LogicalNot_RendersNotPrefix()
    {
        var sql = ChQuery.From<Event>()
            .Where(e => !(e.UserId == 0))
            .ToSql();
        sql.Should().Contain("NOT");
    }

    [Fact]
    public void Unary_Negate_RendersMinusPrefix()
    {
        var sql = ChQuery.From<Event>()
            .Select(e => -e.UserId)
            .ToSql();
        sql.Should().Contain("-");
    }

    // --- Contains as IN ---

    [Fact]
    public void Enumerable_Contains_RendersInList()
    {
        var ids = new[] { 1, 2, 3 };
        var sql = ChQuery.From<Event>().Where(e => ids.Contains(e.UserId)).ToSql();
        sql.Should().Contain("IN");
        sql.Should().Contain("1");
        sql.Should().Contain("2");
        sql.Should().Contain("3");
    }

    [Fact]
    public void ToString_OnColumn_RendersToString()
    {
        var sql = ChQuery.From<Event>().Select(e => e.UserId.ToString()).ToSql();
        sql.Should().Contain("toString(user_id)");
    }

    // --- Negative cases: unsupported translations should throw NotSupportedException ---

    [Fact]
    public void Unsupported_LinqMethod_GroupJoin_Throws()
    {
        var act = () => ChQuery.From<Event>()
            .GroupJoin(ChQuery.From<Event>(), e => e.UserId, i => i.UserId, (e, g) => e)
            .ToSql();

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*GroupJoin*");
    }

    [Fact]
    public void Unsupported_StringMethod_PadLeft_Throws()
    {
        var act = () => ChQuery.From<Event>()
            .Where(e => e.EventName.PadLeft(5) == "    x")
            .ToSql();

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*PadLeft*");
    }

    [Fact]
    public void Unsupported_MathMethod_Atan_Throws()
    {
        var act = () => ChQuery.From<Event>()
            .Select(e => Math.Atan(e.Amount))
            .ToSql();

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*Atan*");
    }

    [Fact]
    public void Unsupported_DateTimeMethod_AddTicks_Throws()
    {
        var act = () => ChQuery.From<Event>()
            .Select(e => e.CreatedAt.AddTicks(100))
            .ToSql();

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*AddTicks*");
    }

    [Fact]
    public void Unsupported_BinaryOperator_LeftShift_Throws()
    {
        var act = () => ChQuery.From<Event>()
            .Where(e => (e.UserId << 1) == 2)
            .ToSql();

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*operator*");
    }
}
