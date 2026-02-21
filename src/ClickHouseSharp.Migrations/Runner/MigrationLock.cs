using System.Data;
using System.Data.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ClickHouseSharp.Sql;

namespace ClickHouseSharp.Migrations.Runner;

public class MigrationLock : IAsyncDisposable
{
    private readonly DbConnection _connection;
    private readonly string _database;
    private readonly MigrationLockOptions _options;
    private readonly string _ownerId;
    private readonly ILogger<MigrationLock> _logger;
    private CancellationTokenSource? _heartbeatCts;
    private Task? _heartbeatTask;
    private DateTime _acquiredAt;

    public MigrationLock(DbConnection connection, string database, MigrationLockOptions? options = null, ILoggerFactory? loggerFactory = null)
    {
        _connection = connection;
        _database = database;
        _options = options ?? new MigrationLockOptions();
        _ownerId = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";
        _logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<MigrationLock>();
    }

    public async Task AcquireAsync(CancellationToken ct = default)
    {
        await EnsureLockTableAsync(ct);

        for (var attempt = 0; attempt < _options.MaxRetries; attempt++)
        {
            // Check current lock state
            var currentOwner = await GetCurrentOwnerAsync(ct);

            if (currentOwner is not null && !currentOwner.IsReleased && !IsStale(currentOwner.Heartbeat))
            {
                // Lock is held by someone else
                _logger.LogWarning("Lock held by {Owner}, retrying (attempt {Attempt}/{MaxRetries})",
                    currentOwner.Owner, attempt + 1, _options.MaxRetries);
                await Task.Delay(_options.RetryDelay, ct);
                continue;
            }

            // Try to acquire
            _acquiredAt = DateTime.UtcNow;
            await InsertLockRowAsync(released: false, ct);

            // Wait for merge/replication
            await Task.Delay(_options.PostInsertDelay, ct);

            // Re-read to verify
            var verifyOwner = await GetCurrentOwnerAsync(ct);
            if (verifyOwner is not null && verifyOwner.Owner == _ownerId && !verifyOwner.IsReleased)
            {
                // We own the lock — start heartbeat
                _logger.LogInformation("Migration lock acquired");
                StartHeartbeat();
                return;
            }

            // Someone else won — back off and retry
            await Task.Delay(_options.RetryDelay, ct);
        }

        _logger.LogError("Could not acquire migration lock after {MaxRetries} attempts", _options.MaxRetries);
        throw new InvalidOperationException(
            $"Could not acquire migration lock after {_options.MaxRetries} attempts. " +
            "Another migration may be running.");
    }

    public async ValueTask DisposeAsync()
    {
        // Stop heartbeat
        if (_heartbeatCts is not null)
        {
            await _heartbeatCts.CancelAsync();
            if (_heartbeatTask is not null)
            {
                try { await _heartbeatTask; } catch (OperationCanceledException) { }
            }
            _heartbeatCts.Dispose();
        }

        // Release lock
        try
        {
            await InsertLockRowAsync(released: true, CancellationToken.None);
            _logger.LogInformation("Migration lock released");
        }
        catch
        {
            // Best effort release — TTL will clean up stale locks
        }

        GC.SuppressFinalize(this);
    }

    private async Task EnsureLockTableAsync(CancellationToken ct)
    {
        var sql = $"""
            CREATE TABLE IF NOT EXISTS {IdentifierQuoter.Quote(_database)}._chsharp_lock
            (
                scope       String,
                owner       String,
                acquired_at DateTime DEFAULT now(),
                heartbeat   DateTime DEFAULT now(),
                released    UInt8 DEFAULT 0,
                version     UInt64
            )
            ENGINE = ReplacingMergeTree(version)
            ORDER BY (scope)
            TTL acquired_at + INTERVAL 15 MINUTE DELETE
            SETTINGS index_granularity = 1
            """;

        await ExecuteNonQueryAsync(sql, ct);
    }

    private async Task InsertLockRowAsync(bool released, CancellationToken ct)
    {
        var releasedBit = released ? 1 : 0;
        var sql = $"""
            INSERT INTO {IdentifierQuoter.Quote(_database)}._chsharp_lock (scope, owner, acquired_at, heartbeat, released, version)
            VALUES ('migrations', '{Escape(_ownerId)}', now(), now(), {releasedBit}, toUnixTimestamp(now()))
            """;

        await ExecuteNonQueryAsync(sql, ct);
    }

    private async Task<LockState?> GetCurrentOwnerAsync(CancellationToken ct)
    {
        var sql = $"""
            SELECT owner, heartbeat, released
            FROM {IdentifierQuoter.Quote(_database)}._chsharp_lock FINAL
            WHERE scope = 'migrations'
            """;

        if (_connection.State != ConnectionState.Open)
            await _connection.OpenAsync(ct);

        await using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        if (await reader.ReadAsync(ct))
        {
            return new LockState(
                reader.GetString(0),
                reader.GetDateTime(1),
                reader.GetByte(2) == 1
            );
        }

        return null;
    }

    private bool IsStale(DateTime heartbeat) =>
        DateTime.UtcNow - heartbeat > _options.StalenessThreshold;

    private void StartHeartbeat()
    {
        _heartbeatCts = new CancellationTokenSource();
        var token = _heartbeatCts.Token;
        _heartbeatTask = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(_options.HeartbeatInterval, token);
                try
                {
                    await InsertLockRowAsync(released: false, token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    _logger.LogWarning("Lock heartbeat failed");
                }
            }
        }, token);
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

    private sealed record LockState(string Owner, DateTime Heartbeat, bool IsReleased);
}
