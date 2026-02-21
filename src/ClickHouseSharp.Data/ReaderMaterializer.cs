using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;
using ClickHouseSharp.Query;

namespace ClickHouseSharp.Data;

internal sealed class ReaderMaterializer<T> where T : new()
{
    private readonly ColumnNamingConvention _naming;
    private Func<DbDataReader, T>? _compiledMapper;

    internal ReaderMaterializer(ColumnNamingConvention naming)
    {
        _naming = naming;
    }

    public async Task<List<T>> MaterializeAsync(DbDataReader reader, CancellationToken ct)
    {
        var results = new List<T>();

        if (!await reader.ReadAsync(ct))
            return results;

        // Build mapper on first row (now we know the column layout)
        _compiledMapper ??= BuildMapper(reader);

        do
        {
            results.Add(_compiledMapper(reader));
        }
        while (await reader.ReadAsync(ct));

        return results;
    }

    private Func<DbDataReader, T> BuildMapper(DbDataReader reader)
    {
        var readerParam = Expression.Parameter(typeof(DbDataReader), "reader");
        var bindings = new List<MemberBinding>();

        var properties = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanWrite)
            .ToArray();

        // Build a column name → ordinal lookup
        var columnOrdinals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < reader.FieldCount; i++)
        {
            columnOrdinals[reader.GetName(i)] = i;
        }

        foreach (var prop in properties)
        {
            var columnName = _naming.GetColumnName(prop);

            if (!columnOrdinals.TryGetValue(columnName, out var ordinal))
                continue;

            // reader.GetValue(ordinal)
            var getValueCall = Expression.Call(
                readerParam,
                typeof(DbDataReader).GetMethod(nameof(DbDataReader.GetValue))!,
                Expression.Constant(ordinal));

            // Handle nullable and type conversions
            var propertyType = prop.PropertyType;
            var underlyingType = Nullable.GetUnderlyingType(propertyType);

            Expression valueExpression;

            if (underlyingType is not null)
            {
                // Nullable type: check for DBNull
                var isDbNull = Expression.Call(
                    readerParam,
                    typeof(DbDataReader).GetMethod(nameof(DbDataReader.IsDBNull))!,
                    Expression.Constant(ordinal));

                var converted = BuildConvertExpression(getValueCall, underlyingType);
                var nullableConstructor = propertyType.GetConstructor([underlyingType])!;

                valueExpression = Expression.Condition(
                    isDbNull,
                    Expression.Default(propertyType),
                    Expression.New(nullableConstructor, converted));
            }
            else
            {
                valueExpression = BuildConvertExpression(getValueCall, propertyType);
            }

            bindings.Add(Expression.Bind(prop, valueExpression));
        }

        var body = Expression.MemberInit(Expression.New(typeof(T)), bindings);
        var lambda = Expression.Lambda<Func<DbDataReader, T>>(body, readerParam);
        return lambda.Compile();
    }

    private static Expression BuildConvertExpression(Expression rawValue, Type targetType)
    {
        // Use Convert.To* for numeric types to handle ClickHouse's UInt64 returns
        if (targetType == typeof(int))
            return Expression.Call(typeof(Convert), nameof(Convert.ToInt32), null, rawValue);
        if (targetType == typeof(long))
            return Expression.Call(typeof(Convert), nameof(Convert.ToInt64), null, rawValue);
        if (targetType == typeof(short))
            return Expression.Call(typeof(Convert), nameof(Convert.ToInt16), null, rawValue);
        if (targetType == typeof(byte))
            return Expression.Call(typeof(Convert), nameof(Convert.ToByte), null, rawValue);
        if (targetType == typeof(uint))
            return Expression.Call(typeof(Convert), nameof(Convert.ToUInt32), null, rawValue);
        if (targetType == typeof(ulong))
            return Expression.Call(typeof(Convert), nameof(Convert.ToUInt64), null, rawValue);
        if (targetType == typeof(double))
            return Expression.Call(typeof(Convert), nameof(Convert.ToDouble), null, rawValue);
        if (targetType == typeof(float))
            return Expression.Call(typeof(Convert), nameof(Convert.ToSingle), null, rawValue);
        if (targetType == typeof(decimal))
            return Expression.Call(typeof(Convert), nameof(Convert.ToDecimal), null, rawValue);
        if (targetType == typeof(bool))
            return Expression.Call(typeof(Convert), nameof(Convert.ToBoolean), null, rawValue);
        if (targetType == typeof(string))
            return Expression.Call(typeof(Convert), nameof(Convert.ToString), null, rawValue);
        if (targetType == typeof(DateTime))
            return Expression.Call(typeof(Convert), nameof(Convert.ToDateTime), null, rawValue);

        // Default: cast
        return Expression.Convert(rawValue, targetType);
    }
}

internal static class ReaderMaterializer
{
    public static ReaderMaterializer<T> Create<T>(ColumnNamingConvention naming) where T : new()
        => new(naming);
}
