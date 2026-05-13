using System.Data.Common;
using CH.Toolkit.Migrations.Runner;
using CH.Toolkit.Migrations.Stepwise;

namespace CH.Toolkit.IntegrationTests;

public sealed record StepRow(
    string MigrationId,
    int StepIndex,
    string OpKind,
    string OpChecksum,
    string SqlPreview,
    DateTime AppliedAt,
    string AppliedBy);

public sealed record HistoryRow(
    string Id,
    string Name,
    string Checksum,
    DateTime AppliedAt);

internal static class TestHelpers
{
    public static async Task ExecuteAsync(DbConnection conn, string sql, CancellationToken ct = default)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public static async Task<string> CreateUniqueDatabaseAsync(DbConnection conn, string prefix, CancellationToken ct = default)
    {
        var dbName = $"test_{prefix}_{Guid.NewGuid():N}";
        if (dbName.Length > 40)
            dbName = dbName[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}", ct);
        return dbName;
    }

    public static async Task<bool> TableExistsAsync(DbConnection conn, string db, string table)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT count() FROM system.tables WHERE database = '{db}' AND name = '{table}'";
        var r = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(r) > 0;
    }

    public static async Task<bool> ColumnExistsAsync(DbConnection conn, string db, string table, string column)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            $"SELECT count() FROM system.columns WHERE database = '{db}' AND table = '{table}' AND name = '{column}'";
        var r = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(r) > 0;
    }

    public static async Task<bool> IndexExistsAsync(DbConnection conn, string db, string table, string indexName)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            $"SELECT count() FROM system.data_skipping_indices WHERE database = '{db}' AND table = '{table}' AND name = '{indexName}'";
        var r = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(r) > 0;
    }

    public static async Task<bool> ProjectionExistsAsync(DbConnection conn, string db, string table, string projectionName)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            $"SELECT count() FROM system.projections WHERE database = '{db}' AND table = '{table}' AND name = '{projectionName}'";
        var r = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(r) > 0;
    }

    public static async Task<bool> MaterializedViewExistsAsync(DbConnection conn, string db, string view)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            $"SELECT count() FROM system.tables WHERE database = '{db}' AND name = '{view}' AND engine = 'MaterializedView'";
        var r = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(r) > 0;
    }

    public static async Task<bool> DictionaryExistsAsync(DbConnection conn, string db, string dict)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            $"SELECT count() FROM system.dictionaries WHERE database = '{db}' AND name = '{dict}'";
        var r = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(r) > 0;
    }

    public static async Task<IReadOnlyList<StepRow>> ReadStepsAsync(DbConnection conn, string db, string migrationId)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT migration_id, step_index, op_kind, op_checksum, sql_preview, applied_at, applied_by
            FROM {db}._chsharp_migration_steps
            WHERE migration_id = '{migrationId}'
            ORDER BY step_index
            """;
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<StepRow>();
        while (await reader.ReadAsync())
        {
            rows.Add(new StepRow(
                reader.GetString(0),
                (int)reader.GetFieldValue<uint>(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetDateTime(5),
                reader.GetString(6)));
        }
        return rows;
    }

    public static async Task<IReadOnlyList<HistoryRow>> ReadHistoryAsync(DbConnection conn, string db)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT id, name, checksum, applied_at FROM {db}._chsharp_migrations ORDER BY id";
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<HistoryRow>();
        while (await reader.ReadAsync())
        {
            rows.Add(new HistoryRow(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetDateTime(3)));
        }
        return rows;
    }

    public static StepwiseMigrationRunner BuildStepwiseRunner(
        DbConnection conn,
        string dbName,
        out MigrationHistoryStore historyStore,
        MigrationRunnerOptions? options = null)
    {
        historyStore = new MigrationHistoryStore(conn, dbName);
        var lockOptions = new MigrationLockOptions
        {
            PostInsertDelay = TimeSpan.FromMilliseconds(500),
            HeartbeatInterval = TimeSpan.FromSeconds(5)
        };
        var migrationLock = new MigrationLock(conn, dbName, lockOptions);
        var executor = new DbConnectionSqlExecutor(conn);
        var stepStore = new MigrationStepStore(conn, dbName);
        var runnerOptions = options is null
            ? new MigrationRunnerOptions { Database = dbName }
            : options with { Database = dbName };
        return new StepwiseMigrationRunner(
            executor, stepStore, historyStore, migrationLock, runnerOptions);
    }
}
