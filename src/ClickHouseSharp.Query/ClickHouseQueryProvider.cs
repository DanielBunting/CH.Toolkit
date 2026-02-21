using System.Linq.Expressions;
using ClickHouseSharp.Sql;

namespace ClickHouseSharp.Query;

internal class ClickHouseQueryProvider : IQueryProvider
{
    private readonly ColumnNamingConvention _naming;

    public ClickHouseQueryProvider(ColumnNamingConvention? naming = null)
    {
        _naming = naming ?? ColumnNamingConvention.SnakeCase;
    }

    public IQueryable CreateQuery(Expression expression)
    {
        var elementType = GetElementType(expression.Type);
        var queryType = typeof(ClickHouseQuery<>).MakeGenericType(elementType);
        return (IQueryable)Activator.CreateInstance(queryType,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
            null, [this, expression], null)!;
    }

    public IQueryable<TElement> CreateQuery<TElement>(Expression expression)
        => new ClickHouseQuery<TElement>(this, expression);

    public object? Execute(Expression expression)
        => throw new NotSupportedException(
            "Query execution is not supported. Use ToSql() to generate SQL.");

    public TResult Execute<TResult>(Expression expression)
        => throw new NotSupportedException(
            "Query execution is not supported. Use ToSql() to generate SQL.");

    internal string Translate(Expression expression)
    {
        var visitor = new ClickHouseExpressionVisitor(_naming);
        var astNode = visitor.Translate(expression);
        var renderer = new ClickHouseSqlRenderer();
        return renderer.Render(astNode);
    }

    private static Type GetElementType(Type type)
    {
        if (type.IsGenericType)
        {
            var genericDef = type.GetGenericTypeDefinition();
            if (genericDef == typeof(IQueryable<>) || genericDef == typeof(IOrderedQueryable<>))
                return type.GetGenericArguments()[0];
        }

        foreach (var iface in type.GetInterfaces())
        {
            if (iface.IsGenericType && iface.GetGenericTypeDefinition() == typeof(IQueryable<>))
                return iface.GetGenericArguments()[0];
        }

        throw new ArgumentException($"Cannot determine element type from {type}");
    }
}
