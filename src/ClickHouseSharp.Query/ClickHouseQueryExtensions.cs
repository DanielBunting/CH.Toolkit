using System.Linq.Expressions;
using System.Reflection;
using ClickHouseSharp.Sql;

namespace ClickHouseSharp.Query;

public static class ClickHouseQueryExtensions
{
    // ── PREWHERE ──

    public static IClickHouseQueryable<T> Prewhere<T>(
        this IClickHouseQueryable<T> source,
        Expression<Func<T, bool>> predicate)
    {
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.Prewhere<T>(),
                source.Expression,
                Expression.Quote(predicate)));
    }

    // ── FINAL ──

    public static IClickHouseQueryable<T> Final<T>(
        this IClickHouseQueryable<T> source)
    {
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.Final<T>(),
                source.Expression));
    }

    // ── SAMPLE ──

    public static IClickHouseQueryable<T> Sample<T>(
        this IClickHouseQueryable<T> source,
        double fraction)
    {
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.SampleFraction<T>(),
                source.Expression,
                Expression.Constant(fraction)));
    }

    public static IClickHouseQueryable<T> Sample<T>(
        this IClickHouseQueryable<T> source,
        double fraction,
        double offset)
    {
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.SampleFractionOffset<T>(),
                source.Expression,
                Expression.Constant(fraction),
                Expression.Constant(offset)));
    }

    // ── LIMIT BY ──

    public static IClickHouseQueryable<TSource> LimitBy<TSource, TKey>(
        this IClickHouseQueryable<TSource> source,
        int count,
        Expression<Func<TSource, TKey>> keySelector)
    {
        return (IClickHouseQueryable<TSource>)source.Provider.CreateQuery<TSource>(
            Expression.Call(
                null,
                CachedMethodInfo.LimitBy<TSource, TKey>(),
                source.Expression,
                Expression.Constant(count),
                Expression.Quote(keySelector)));
    }

    // ── GROUP BY modifiers ──

    public static IClickHouseQueryable<T> WithTotals<T>(
        this IClickHouseQueryable<T> source)
    {
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.WithTotals<T>(),
                source.Expression));
    }

    public static IClickHouseQueryable<T> WithRollup<T>(
        this IClickHouseQueryable<T> source)
    {
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.WithRollup<T>(),
                source.Expression));
    }

    public static IClickHouseQueryable<T> WithCube<T>(
        this IClickHouseQueryable<T> source)
    {
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.WithCube<T>(),
                source.Expression));
    }

    // ── ARRAY JOIN ──

    public static IClickHouseQueryable<T> ArrayJoin<T>(
        this IClickHouseQueryable<T> source,
        Expression<Func<T, object>> arrayColumn)
    {
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.ArrayJoin<T>(),
                source.Expression,
                Expression.Quote(arrayColumn)));
    }

    public static IClickHouseQueryable<T> LeftArrayJoin<T>(
        this IClickHouseQueryable<T> source,
        Expression<Func<T, object>> arrayColumn)
    {
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.LeftArrayJoin<T>(),
                source.Expression,
                Expression.Quote(arrayColumn)));
    }

    // ── SETTINGS ──

    public static IClickHouseQueryable<T> Setting<T>(
        this IClickHouseQueryable<T> source,
        string key, string value)
    {
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.Setting<T>(),
                source.Expression,
                Expression.Constant(key),
                Expression.Constant(value)));
    }

    // ── DISTINCT ON ──

    public static IClickHouseQueryable<T> DistinctOn<T, TKey>(
        this IClickHouseQueryable<T> source,
        Expression<Func<T, TKey>> keySelector)
    {
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.DistinctOn<T, TKey>(),
                source.Expression,
                Expression.Quote(keySelector)));
    }

    // ── ToSql for any IQueryable backed by our provider ──

    public static string ToSql<T>(this IQueryable<T> source)
    {
        if (source is IClickHouseQueryable<T> chq)
            return chq.ToSql();

        if (source.Provider is ClickHouseQueryProvider provider)
            return provider.Translate(source.Expression);

        throw new InvalidOperationException(
            "ToSql() can only be called on queries created by Query.From<T>().");
    }

    // ── IQueryable<T> overloads (for use after standard LINQ operators) ──

    public static IClickHouseQueryable<T> Prewhere<T>(
        this IQueryable<T> source,
        Expression<Func<T, bool>> predicate)
    {
        EnsureClickHouseProvider(source);
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.Prewhere<T>(),
                source.Expression,
                Expression.Quote(predicate)));
    }

    public static IClickHouseQueryable<T> Final<T>(this IQueryable<T> source)
    {
        EnsureClickHouseProvider(source);
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.Final<T>(),
                source.Expression));
    }

    public static IClickHouseQueryable<T> Sample<T>(this IQueryable<T> source, double fraction)
    {
        EnsureClickHouseProvider(source);
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.SampleFraction<T>(),
                source.Expression,
                Expression.Constant(fraction)));
    }

    public static IClickHouseQueryable<TSource> LimitBy<TSource, TKey>(
        this IQueryable<TSource> source,
        int count,
        Expression<Func<TSource, TKey>> keySelector)
    {
        EnsureClickHouseProvider(source);
        return (IClickHouseQueryable<TSource>)source.Provider.CreateQuery<TSource>(
            Expression.Call(
                null,
                CachedMethodInfo.LimitBy<TSource, TKey>(),
                source.Expression,
                Expression.Constant(count),
                Expression.Quote(keySelector)));
    }

    public static IClickHouseQueryable<T> WithTotals<T>(this IQueryable<T> source)
    {
        EnsureClickHouseProvider(source);
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.WithTotals<T>(),
                source.Expression));
    }

    public static IClickHouseQueryable<T> Setting<T>(
        this IQueryable<T> source, string key, string value)
    {
        EnsureClickHouseProvider(source);
        return (IClickHouseQueryable<T>)source.Provider.CreateQuery<T>(
            Expression.Call(
                null,
                CachedMethodInfo.Setting<T>(),
                source.Expression,
                Expression.Constant(key),
                Expression.Constant(value)));
    }

    private static void EnsureClickHouseProvider<T>(IQueryable<T> source)
    {
        if (source.Provider is not ClickHouseQueryProvider)
            throw new InvalidOperationException(
                "This extension can only be called on queries created by Query.From<T>().");
    }

    // ── Helper to get MethodInfo reflectively ──

    private static class CachedMethodInfo
    {
        // Get the IQueryable<T> overloads (accepts broader types in expression trees)
        public static MethodInfo Prewhere<T>() =>
            FindMethod(nameof(ClickHouseQueryExtensions.Prewhere), typeof(IQueryable<>), 1)
                .MakeGenericMethod(typeof(T));

        public static MethodInfo Final<T>() =>
            FindMethod(nameof(ClickHouseQueryExtensions.Final), typeof(IQueryable<>), 1)
                .MakeGenericMethod(typeof(T));

        public static MethodInfo SampleFraction<T>() =>
            GetMethods(nameof(ClickHouseQueryExtensions.Sample))
                .First(m => m.GetParameters().Length == 2 && FirstParamIs(m, typeof(IQueryable<>)))
                .MakeGenericMethod(typeof(T));

        public static MethodInfo SampleFractionOffset<T>() =>
            GetMethods(nameof(ClickHouseQueryExtensions.Sample))
                .First(m => m.GetParameters().Length == 3 && FirstParamIs(m, typeof(IClickHouseQueryable<>)))
                .MakeGenericMethod(typeof(T));

        public static MethodInfo LimitBy<TSource, TKey>() =>
            FindMethod(nameof(ClickHouseQueryExtensions.LimitBy), typeof(IQueryable<>), 2)
                .MakeGenericMethod(typeof(TSource), typeof(TKey));

        public static MethodInfo WithTotals<T>() =>
            FindMethod(nameof(ClickHouseQueryExtensions.WithTotals), typeof(IQueryable<>), 1)
                .MakeGenericMethod(typeof(T));

        public static MethodInfo WithRollup<T>() =>
            FindMethod(nameof(ClickHouseQueryExtensions.WithRollup), typeof(IClickHouseQueryable<>), 1)
                .MakeGenericMethod(typeof(T));

        public static MethodInfo WithCube<T>() =>
            FindMethod(nameof(ClickHouseQueryExtensions.WithCube), typeof(IClickHouseQueryable<>), 1)
                .MakeGenericMethod(typeof(T));

        public static MethodInfo ArrayJoin<T>() =>
            FindMethod(nameof(ClickHouseQueryExtensions.ArrayJoin), typeof(IClickHouseQueryable<>), 1)
                .MakeGenericMethod(typeof(T));

        public static MethodInfo LeftArrayJoin<T>() =>
            FindMethod(nameof(ClickHouseQueryExtensions.LeftArrayJoin), typeof(IClickHouseQueryable<>), 1)
                .MakeGenericMethod(typeof(T));

        public static MethodInfo Setting<T>() =>
            FindMethod(nameof(ClickHouseQueryExtensions.Setting), typeof(IQueryable<>), 1)
                .MakeGenericMethod(typeof(T));

        public static MethodInfo DistinctOn<T, TKey>() =>
            FindMethod(nameof(ClickHouseQueryExtensions.DistinctOn), typeof(IClickHouseQueryable<>), 2)
                .MakeGenericMethod(typeof(T), typeof(TKey));

        private static MethodInfo FindMethod(string name, Type firstParamGenericDef, int typeArgCount) =>
            GetMethods(name)
                .First(m => m.GetGenericArguments().Length == typeArgCount && FirstParamIs(m, firstParamGenericDef));

        private static bool FirstParamIs(MethodInfo m, Type genericDef)
        {
            var firstParam = m.GetParameters()[0].ParameterType;
            return firstParam.IsGenericType && firstParam.GetGenericTypeDefinition() == genericDef;
        }

        private static IEnumerable<MethodInfo> GetMethods(string name) =>
            typeof(ClickHouseQueryExtensions)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m.Name == name);
    }
}
