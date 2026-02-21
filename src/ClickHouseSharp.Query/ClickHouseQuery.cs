using System.Collections;
using System.Linq.Expressions;

namespace ClickHouseSharp.Query;

internal class ClickHouseQuery<T> : IClickHouseQueryable<T>
{
    private readonly ClickHouseQueryProvider _provider;
    private readonly Expression _expression;

    internal ClickHouseQuery(ClickHouseQueryProvider provider)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _expression = Expression.Constant(this);
    }

    internal ClickHouseQuery(ClickHouseQueryProvider provider, Expression expression)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _expression = expression ?? throw new ArgumentNullException(nameof(expression));
    }

    // Table metadata (set by Query.From<T>())
    internal string? Database { get; init; }
    internal string? TableName { get; init; }
    internal string? TableFunctionName { get; init; }
    internal string[]? TableFunctionArgs { get; init; }

    public Type ElementType => typeof(T);
    public Expression Expression => _expression;
    public IQueryProvider Provider => _provider;

    public string ToSql() => _provider.Translate(_expression);

    public IEnumerator<T> GetEnumerator()
        => throw new NotSupportedException(
            "Query enumeration is not supported. Use ToSql() to generate SQL, " +
            "or use ClickHouse.Driver to execute queries.");

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
