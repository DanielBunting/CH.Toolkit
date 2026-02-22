using ClickHouseSharp.Query;

namespace ClickHouseSharp.Data;

/// <summary>Represents a typed reference to a ClickHouse table, providing query and insert operations.</summary>
/// <typeparam name="T">The row type.</typeparam>
public class ClickHouseSet<T> where T : new()
{
    private readonly ClickHouseContext _context;
    private readonly string _database;
    private readonly string _tableName;

    internal ClickHouseSet(ClickHouseContext context, string database, string tableName)
    {
        _context = context;
        _database = database;
        _tableName = tableName;
    }

    /// <summary>Returns an <see cref="IClickHouseQueryable{T}"/> for building LINQ-style queries.</summary>
    /// <returns>A queryable over this table.</returns>
    public IClickHouseQueryable<T> AsQueryable()
    {
        return Query.Query.From<T>(_database, _tableName);
    }

    /// <summary>Executes a SELECT * query and returns all rows as a list.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A list of all rows in the table.</returns>
    public async Task<List<T>> ToListAsync(CancellationToken ct = default)
    {
        var sql = AsQueryable().ToSql();
        return await _context.QueryAsync<T>(sql, ct);
    }

    /// <summary>Bulk-inserts multiple rows.</summary>
    /// <param name="rows">The rows to insert.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task InsertAsync(IEnumerable<T> rows, CancellationToken ct = default)
    {
        await _context.BulkInsertAsync(_tableName, rows, ct);
    }

    /// <summary>Inserts a single row.</summary>
    /// <param name="row">The row to insert.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task InsertAsync(T row, CancellationToken ct = default)
    {
        await _context.BulkInsertAsync(_tableName, [row], ct);
    }
}
