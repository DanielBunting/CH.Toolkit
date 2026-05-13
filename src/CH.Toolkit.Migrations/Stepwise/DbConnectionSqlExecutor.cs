using System.Data;
using System.Data.Common;

namespace CH.Toolkit.Migrations.Stepwise;

/// <summary>
/// Production <see cref="ISqlExecutor"/> backed by a <see cref="DbConnection"/>. Mirrors the
/// shape of the inline SQL execution previously embedded in <c>MigrationRunner</c>.
/// </summary>
internal sealed class DbConnectionSqlExecutor : ISqlExecutor
{
    private readonly DbConnection _connection;

    public DbConnectionSqlExecutor(DbConnection connection)
    {
        _connection = connection;
    }

    public async Task ExecuteAsync(string sql, CancellationToken ct)
    {
        if (_connection.State != ConnectionState.Open)
            await _connection.OpenAsync(ct);

        await using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
