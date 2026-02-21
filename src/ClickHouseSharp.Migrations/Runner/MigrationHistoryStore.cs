using System.Data;
using System.Data.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ClickHouseSharp.Sql;

namespace ClickHouseSharp.Migrations.Runner;

internal class MigrationHistoryStore
{
    private readonly DbConnection _connection;
    private readonly string _database;
    private readonly ILogger<MigrationHistoryStore> _logger;

    public MigrationHistoryStore(DbConnection connection, string database, ILoggerFactory? loggerFactory = null)
    {
        _connection = connection;
        _database = database;
        _logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<MigrationHistoryStore>();
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        _logger.LogDebug("Ensuring migration history table exists");

        var sql = $"""
            CREATE TABLE IF NOT EXISTS {IdentifierQuoter.Quote(_database)}._chsharp_migrations
            (
                id          String,
                name        String,
                checksum    String,
                applied_at  DateTime64(3) DEFAULT now64(3)
            )
            ENGINE = MergeTree()
            ORDER BY (id)
            SETTINGS index_granularity = 1
            """;

        await ExecuteNonQueryAsync(sql, ct);
    }

    public async Task<IReadOnlyList<AppliedMigration>> GetAppliedAsync(CancellationToken ct = default)
    {
        var sql = $"""
            SELECT id, name, checksum, applied_at
            FROM {IdentifierQuoter.Quote(_database)}._chsharp_migrations
            ORDER BY id
            """;

        if (_connection.State != ConnectionState.Open)
            await _connection.OpenAsync(ct);

        await using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var results = new List<AppliedMigration>();
        while (await reader.ReadAsync(ct))
        {
            results.Add(new AppliedMigration(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetDateTime(3)
            ));
        }
        return results;
    }

    public async Task RecordAsync(AppliedMigration migration, CancellationToken ct = default)
    {
        _logger.LogDebug("Recording migration {MigrationId} ({MigrationName})", migration.Id, migration.Name);

        var sql = $"""
            INSERT INTO {IdentifierQuoter.Quote(_database)}._chsharp_migrations (id, name, checksum)
            VALUES ('{Escape(migration.Id)}', '{Escape(migration.Name)}', '{Escape(migration.Checksum)}')
            """;

        await ExecuteNonQueryAsync(sql, ct);
    }

    private async Task ExecuteNonQueryAsync(string sql, CancellationToken ct)
    {
        if (_connection.State != ConnectionState.Open)
            await _connection.OpenAsync(ct);

        await using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static string Escape(string s) => s.Replace("'", "\\'");
}
