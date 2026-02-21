namespace ClickHouseSharp.Query;

/// <summary>
/// Extension methods for specifying window function OVER clauses in LINQ expressions.
/// These methods throw at runtime — they exist only for expression tree capture.
/// </summary>
public static class ChWindow
{
    private const string Msg =
        "This method should not be called directly. It exists only for LINQ expression translation.";

    public static T Over<T>(this T value) => throw new InvalidOperationException(Msg);
    public static T OverPartitionBy<T, TKey>(this T value, TKey key) => throw new InvalidOperationException(Msg);
    public static T OverOrderBy<T, TKey>(this T value, TKey key) => throw new InvalidOperationException(Msg);
    public static T OverOrderByDesc<T, TKey>(this T value, TKey key) => throw new InvalidOperationException(Msg);
    public static T OverPartitionByOrderBy<T, TP, TO>(this T value, TP partKey, TO orderKey) => throw new InvalidOperationException(Msg);
    public static T OverPartitionByOrderByDesc<T, TP, TO>(this T value, TP partKey, TO orderKey) => throw new InvalidOperationException(Msg);
}
