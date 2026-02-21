namespace ClickHouseSharp.Query;

/// <summary>
/// ClickHouse function stubs for use in LINQ expressions.
/// These methods throw at runtime — they exist only for expression tree capture.
/// </summary>
public static class Ch
{
    private const string Msg =
        "This method should not be called directly. It exists only for LINQ expression translation.";

    // ── Window functions ──
    public static long RowNumber() => throw new InvalidOperationException(Msg);
    public static long Rank() => throw new InvalidOperationException(Msg);
    public static long DenseRank() => throw new InvalidOperationException(Msg);
    public static long Ntile(int buckets) => throw new InvalidOperationException(Msg);
    public static T Lag<T>(T value, int offset = 1) => throw new InvalidOperationException(Msg);
    public static T Lead<T>(T value, int offset = 1) => throw new InvalidOperationException(Msg);
    public static T FirstValue<T>(T value) => throw new InvalidOperationException(Msg);
    public static T LastValue<T>(T value) => throw new InvalidOperationException(Msg);
    public static T NthValue<T>(T value, int n) => throw new InvalidOperationException(Msg);

    // ── Aggregate functions ──
    public static long Uniq<T>(T value) => throw new InvalidOperationException(Msg);
    public static long UniqExact<T>(T value) => throw new InvalidOperationException(Msg);
    public static T ArgMin<T, TArg>(T value, TArg arg) => throw new InvalidOperationException(Msg);
    public static T ArgMax<T, TArg>(T value, TArg arg) => throw new InvalidOperationException(Msg);
    public static T Any<T>(T value) => throw new InvalidOperationException(Msg);
    public static T AnyLast<T>(T value) => throw new InvalidOperationException(Msg);
    public static T[] GroupArray<T>(T value) => throw new InvalidOperationException(Msg);
    public static string GroupUniqArray<T>(T value) => throw new InvalidOperationException(Msg);
    public static double Quantile(double level, double value) => throw new InvalidOperationException(Msg);
    public static long CountIf(bool condition) => throw new InvalidOperationException(Msg);
    public static T SumIf<T>(T value, bool condition) => throw new InvalidOperationException(Msg);

    // ── Date/time functions ──
    public static DateTime ToDate(object expr) => throw new InvalidOperationException(Msg);
    public static DateTime ToDateTime(object expr) => throw new InvalidOperationException(Msg);
    public static int ToYYYYMM(DateTime dt) => throw new InvalidOperationException(Msg);
    public static DateTime ToStartOfDay(DateTime dt) => throw new InvalidOperationException(Msg);
    public static DateTime ToStartOfMonth(DateTime dt) => throw new InvalidOperationException(Msg);
    public static DateTime ToStartOfWeek(DateTime dt) => throw new InvalidOperationException(Msg);
    public static DateTime ToStartOfHour(DateTime dt) => throw new InvalidOperationException(Msg);
    public static DateTime ToStartOfMinute(DateTime dt) => throw new InvalidOperationException(Msg);
    public static DateTime ToStartOfInterval(DateTime dt, string interval) => throw new InvalidOperationException(Msg);
    public static DateTime DateAdd(string unit, int amount, DateTime dt) => throw new InvalidOperationException(Msg);
    public static DateTime DateSub(string unit, int amount, DateTime dt) => throw new InvalidOperationException(Msg);
    public static DateTime Now() => throw new InvalidOperationException(Msg);
    public static DateTime Today() => throw new InvalidOperationException(Msg);
    public static DateTime Yesterday() => throw new InvalidOperationException(Msg);

    // ── Type conversion ──
    public static T Cast<T>(object value) => throw new InvalidOperationException(Msg);
    public static string ToString(object value) => throw new InvalidOperationException(Msg);
    public static int ToInt32(object value) => throw new InvalidOperationException(Msg);
    public static long ToInt64(object value) => throw new InvalidOperationException(Msg);
    public static double ToFloat64(object value) => throw new InvalidOperationException(Msg);

    // ── String/Array functions ──
    public static bool Has<T>(T[] array, T element) => throw new InvalidOperationException(Msg);
    public static int Position(string haystack, string needle) => throw new InvalidOperationException(Msg);
    public static bool Match(string value, string pattern) => throw new InvalidOperationException(Msg);
    public static string Concat(params string[] values) => throw new InvalidOperationException(Msg);

    // ── Hash functions ──
    public static long CityHash64(params object[] values) => throw new InvalidOperationException(Msg);
    public static long SipHash64(params object[] values) => throw new InvalidOperationException(Msg);

    // ── Aggregate combinators: -If ──
    public static double AvgIf(double value, bool condition) => throw new InvalidOperationException(Msg);
    public static T MinIf<T>(T value, bool condition) => throw new InvalidOperationException(Msg);
    public static T MaxIf<T>(T value, bool condition) => throw new InvalidOperationException(Msg);
    public static long UniqIf<T>(T value, bool condition) => throw new InvalidOperationException(Msg);
    public static long UniqExactIf<T>(T value, bool condition) => throw new InvalidOperationException(Msg);

    // ── Aggregate combinators: -OrDefault ──
    public static T SumOrDefault<T>(T value) => throw new InvalidOperationException(Msg);
    public static double AvgOrDefault(double value) => throw new InvalidOperationException(Msg);

    // ── Aggregate combinators: -State / -Merge ──
    public static long UniqState<T>(T value) => throw new InvalidOperationException(Msg);
    public static T SumState<T>(T value) => throw new InvalidOperationException(Msg);
    public static long CountState() => throw new InvalidOperationException(Msg);
    public static long UniqMerge<T>(T value) => throw new InvalidOperationException(Msg);
    public static T SumMerge<T>(T value) => throw new InvalidOperationException(Msg);
    public static long CountMerge<T>(T value) => throw new InvalidOperationException(Msg);

    // ── Generic aggregate escape hatch ──
    public static T Aggregate<T>(string functionName, params object[] args) => throw new InvalidOperationException(Msg);

    // ── Conditional ──
    public static T If<T>(bool condition, T thenValue, T elseValue) => throw new InvalidOperationException(Msg);
    public static T MultiIf<T>(params object[] args) => throw new InvalidOperationException(Msg);

    // ── Dictionary functions ──
    public static T DictGet<T>(string dictName, string attrName, object key) => throw new InvalidOperationException(Msg);
    public static T DictGetOrDefault<T>(string dictName, string attrName, object key, T defaultValue) => throw new InvalidOperationException(Msg);
    public static bool DictHas(string dictName, object key) => throw new InvalidOperationException(Msg);

    // ── Parameterized queries ──
    public static T Param<T>(string name) => throw new InvalidOperationException(Msg);

    // ── Raw SQL escape hatch ──
    public static T Raw<T>(string sql) => throw new InvalidOperationException(Msg);
    public static bool RawCondition(string sql) => throw new InvalidOperationException(Msg);
}
