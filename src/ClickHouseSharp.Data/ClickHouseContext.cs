using System.Collections;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Reflection;
using ClickHouse.Driver;
using ClickHouse.Driver.ADO;
using ClickHouseSharp.Query;

namespace ClickHouseSharp.Data;

/// <summary>Provides a connection-scoped entry point for querying and writing data to ClickHouse.</summary>
public class ClickHouseContext : IAsyncDisposable
{
    private readonly ClickHouseContextOptions _options;
    private ClickHouseConnection? _connection;
    private ClickHouseClient? _client;

    public ClickHouseContext(ClickHouseContextOptions options)
    {
        _options = options;
    }

    /// <summary>Gets the context options.</summary>
    public ClickHouseContextOptions Options => _options;

    internal async Task<DbConnection> GetConnectionAsync(CancellationToken ct = default)
    {
        if (_connection is null)
        {
            _connection = new ClickHouseConnection(_options.ConnectionString);
            await _connection.OpenAsync(ct);
        }
        else if (_connection.State != ConnectionState.Open)
        {
            await _connection.OpenAsync(ct);
        }

        return _connection;
    }

    private ClickHouseClient GetClient()
    {
        return _client ??= new ClickHouseClient(_options.ConnectionString);
    }

    /// <summary>Returns a typed set for the table derived from <typeparamref name="T"/> using the configured naming convention.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <returns>A <see cref="ClickHouseSet{T}"/> bound to the derived table name.</returns>
    public ClickHouseSet<T> Set<T>() where T : new()
    {
        var tableName = _options.NamingConvention.GetTableName(typeof(T));
        return new ClickHouseSet<T>(this, _options.Database, tableName);
    }

    /// <summary>Returns a typed set for the specified table name.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="tableName">The ClickHouse table name.</param>
    /// <returns>A <see cref="ClickHouseSet{T}"/> bound to <paramref name="tableName"/>.</returns>
    public ClickHouseSet<T> Set<T>(string tableName) where T : new()
    {
        return new ClickHouseSet<T>(this, _options.Database, tableName);
    }

    /// <summary>Executes raw SQL and materializes the result set into a list of <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The row type to materialize.</typeparam>
    /// <param name="sql">The SQL query to execute.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A list of materialized rows.</returns>
    public async Task<List<T>> QueryAsync<T>(string sql, CancellationToken ct = default) where T : new()
    {
        var connection = await GetConnectionAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var materializer = ReaderMaterializer.Create<T>(_options.NamingConvention);
        return await materializer.MaterializeAsync(reader, ct);
    }

    /// <summary>Executes a DDL or DML statement.</summary>
    /// <param name="sql">The SQL statement to execute.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task ExecuteAsync(string sql, CancellationToken ct = default)
    {
        var connection = await GetConnectionAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Bulk-inserts rows into the table derived from the type name.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="rows">The rows to insert.</param>
    /// <param name="ct">Cancellation token.</param>
    public Task BulkInsertAsync<T>(IEnumerable<T> rows, CancellationToken ct = default)
    {
        var tableName = _options.NamingConvention.GetTableName(typeof(T));
        return BulkInsertAsync(tableName, rows, ct);
    }

    /// <summary>Bulk-inserts rows into the specified table.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="tableName">The target table name.</param>
    /// <param name="rows">The rows to insert.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task BulkInsertAsync<T>(string tableName, IEnumerable<T> rows, CancellationToken ct = default)
    {
        var properties = typeof(T).GetProperties()
            .Where(p => p.CanRead)
            .ToArray();

        if (properties.Length == 0)
            return;

        // Peek at the first element to avoid calling the driver with an empty sequence.
        using var enumerator = rows.GetEnumerator();
        if (!enumerator.MoveNext())
            return;

        var columnNames = properties
            .Select(p => _options.NamingConvention.GetColumnName(p))
            .ToArray();

        var objectRows = ToObjectArrays(enumerator, properties);
        var qualifiedTable = $"{_options.Database}.{tableName}";
        var client = GetClient();

        await client.InsertBinaryAsync(
            qualifiedTable,
            columnNames,
            objectRows,
            new InsertOptions { BatchSize = _options.BulkInsertBatchSize },
            ct);
    }

    private static IEnumerable<object[]> ToObjectArrays<T>(IEnumerator<T> enumerator, PropertyInfo[] properties)
    {
        // The enumerator has already been advanced to the first element.
        do
        {
            var row = enumerator.Current;
            var values = new object[properties.Length];
            for (var i = 0; i < properties.Length; i++)
            {
                values[i] = properties[i].GetValue(row)!;
            }
            yield return values;
        } while (enumerator.MoveNext());
    }

    internal static string FormatValue(object? value)
    {
        return value switch
        {
            null => "NULL",
            string s => $"'{Escape(s)}'",
            bool b => b ? "1" : "0",
            DateTime dt => $"'{dt:yyyy-MM-dd HH:mm:ss.fff}'",
            DateTimeOffset dto => $"'{dto.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}'",
            DateOnly d => $"'{d:yyyy-MM-dd}'",
            Guid g => $"'{g}'",
            decimal m => m.ToString(CultureInfo.InvariantCulture),
            double d => d.ToString(CultureInfo.InvariantCulture),
            float f => f.ToString(CultureInfo.InvariantCulture),
            Enum e => Convert.ToInt64(e, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            byte[] bytes => $"unhex('{Convert.ToHexString(bytes)}')",
            IEnumerable list => FormatArray(list),
            _ => value.ToString() ?? "NULL"
        };
    }

    private static string FormatArray(IEnumerable list)
    {
        var elements = new List<string>();
        foreach (var item in list)
            elements.Add(FormatValue(item));
        return $"[{string.Join(", ", elements)}]";
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("'", "\\'");

    /// <summary>Releases the underlying connection and client resources.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            _client.Dispose();
            _client = null;
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }

        GC.SuppressFinalize(this);
    }
}
