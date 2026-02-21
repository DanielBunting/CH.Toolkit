using ClickHouseSharp.Query;

namespace ClickHouseSharp.Data;

public static class ClickHouseQueryExecutionExtensions
{
    public static async Task<List<T>> ToListAsync<T>(
        this IClickHouseQueryable<T> query,
        ClickHouseContext context,
        CancellationToken ct = default) where T : new()
    {
        var sql = query.ToSql();
        return await context.QueryAsync<T>(sql, ct);
    }

    public static async Task<T?> FirstOrDefaultAsync<T>(
        this IClickHouseQueryable<T> query,
        ClickHouseContext context,
        CancellationToken ct = default) where T : class, new()
    {
        var limited = query.Take(1);
        var sql = limited.ToSql();
        var results = await context.QueryAsync<T>(sql, ct);
        return results.Count > 0 ? results[0] : null;
    }

    public static async Task<long> CountAsync<T>(
        this IClickHouseQueryable<T> query,
        ClickHouseContext context,
        CancellationToken ct = default)
    {
        // Build a count SQL from the query's SQL
        var innerSql = query.ToSql();
        var countSql = $"SELECT count() FROM ({innerSql})";

        var connection = await context.GetConnectionAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = countSql;
        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt64(result);
    }
}
