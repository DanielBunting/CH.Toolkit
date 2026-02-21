using ClickHouseSharp.Query;

namespace ClickHouseSharp.Data;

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

    public IClickHouseQueryable<T> AsQueryable()
    {
        return Query.Query.From<T>(_database, _tableName);
    }

    public async Task<List<T>> ToListAsync(CancellationToken ct = default)
    {
        var sql = AsQueryable().ToSql();
        return await _context.QueryAsync<T>(sql, ct);
    }

    public async Task InsertAsync(IEnumerable<T> rows, CancellationToken ct = default)
    {
        await _context.BulkInsertAsync(_tableName, rows, ct);
    }

    public async Task InsertAsync(T row, CancellationToken ct = default)
    {
        await _context.BulkInsertAsync(_tableName, [row], ct);
    }
}
