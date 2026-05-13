using System.Data;
using System.Data.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using CH.Toolkit.Sql;

namespace CH.Toolkit.Migrations.Stepwise;

/// <summary>
/// DbConnection-backed implementation of <see cref="IMigrationStepStore"/>. Mirrors the shape
/// and SQL conventions of <see cref="Runner.MigrationHistoryStore"/>, but reads/writes
/// <c>_chsharp_migration_steps</c> for per-op progress tracking.
/// </summary>
internal sealed class MigrationStepStore : IMigrationStepStore
{
    private readonly DbConnection _connection;
    private readonly string _database;
    private readonly ILogger<MigrationStepStore> _logger;

    public MigrationStepStore(DbConnection connection, string database, ILoggerFactory? loggerFactory = null)
    {
        _connection = connection;
        _database = database;
        _logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<MigrationStepStore>();
    }

    public async Task InitializeAsync(CancellationToken ct)
    {
        _logger.LogDebug("Ensuring migration steps table exists");

        var sql = $"""
            CREATE TABLE IF NOT EXISTS {IdentifierQuoter.Quote(_database)}._chsharp_migration_steps
            (
                migration_id  String,
                step_index    UInt32,
                op_kind       String,
                op_checksum   String,
                sql_preview   String,
                applied_at    DateTime64(3) DEFAULT now64(3),
                applied_by    String
            )
            ENGINE = MergeTree()
            ORDER BY (migration_id, step_index)
            SETTINGS index_granularity = 1
            """;

        await ExecuteNonQueryAsync(sql, ct);
    }

    public async Task<IReadOnlyDictionary<int, AppliedStep>> GetAppliedStepsAsync(string migrationId, CancellationToken ct)
    {
        var sql = $"""
            SELECT migration_id, step_index, op_kind, op_checksum, sql_preview, applied_at, applied_by
            FROM {IdentifierQuoter.Quote(_database)}._chsharp_migration_steps
            WHERE migration_id = '{Escape(migrationId)}'
            ORDER BY step_index
            """;

        if (_connection.State != ConnectionState.Open)
            await _connection.OpenAsync(ct);

        await using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var results = new Dictionary<int, AppliedStep>();
        while (await reader.ReadAsync(ct))
        {
            var step = new AppliedStep(
                MigrationId: reader.GetString(0),
                StepIndex: (int)reader.GetFieldValue<uint>(1),
                OpKind: reader.GetString(2),
                OpChecksum: reader.GetString(3),
                SqlPreview: reader.GetString(4),
                AppliedAt: reader.GetDateTime(5),
                AppliedBy: reader.GetString(6));

            // If a step was recorded twice (e.g. retry after partial failure), the latest
            // wins — but we sort ASC by step_index so the second insert overwrites the first
            // in the dictionary, giving us the most recent record.
            results[step.StepIndex] = step;
        }
        return results;
    }

    public async Task RecordAsync(AppliedStep step, CancellationToken ct)
    {
        _logger.LogDebug(
            "Recording step {Index} of migration {MigrationId} ({OpKind})",
            step.StepIndex, step.MigrationId, step.OpKind);

        var sql = $"""
            INSERT INTO {IdentifierQuoter.Quote(_database)}._chsharp_migration_steps
                (migration_id, step_index, op_kind, op_checksum, sql_preview, applied_by)
            VALUES (
                '{Escape(step.MigrationId)}',
                {step.StepIndex},
                '{Escape(step.OpKind)}',
                '{Escape(step.OpChecksum)}',
                '{Escape(step.SqlPreview)}',
                '{Escape(step.AppliedBy)}'
            )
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
