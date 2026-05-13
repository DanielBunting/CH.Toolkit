using System.Data.Common;
using CH.Toolkit.Migrations.Runner;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

[Collection("ClickHouse")]
public class MigrationLockTests
{
    private readonly ClickHouseFixture _fixture;

    public MigrationLockTests(ClickHouseFixture fixture) => _fixture = fixture;

    private static MigrationLockOptions FastOptions(int maxRetries = 10) => new()
    {
        PostInsertDelay = TimeSpan.FromMilliseconds(300),
        HeartbeatInterval = TimeSpan.FromMilliseconds(500),
        RetryDelay = TimeSpan.FromMilliseconds(200),
        MaxRetries = maxRetries,
    };

    [Fact]
    public async Task AcquireAndRelease()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_lock_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            var options = new MigrationLockOptions
            {
                PostInsertDelay = TimeSpan.FromMilliseconds(500),
                HeartbeatInterval = TimeSpan.FromSeconds(5)
            };

            var migrationLock = new MigrationLock(conn, dbName, options);
            await migrationLock.AcquireAsync();

            // Lock acquired successfully — dispose releases it
            await migrationLock.DisposeAsync();

            // Should be able to acquire again
            var lock2 = new MigrationLock(conn, dbName, options);
            await lock2.AcquireAsync();
            await lock2.DisposeAsync();
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task Acquire_LockHeldByAnotherConnection_BlocksUntilReleased()
    {
        await using var setup = _fixture.CreateConnection();
        await setup.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(setup, "lock_block");
        try
        {
            await using var connA = _fixture.CreateConnection();
            await using var connB = _fixture.CreateConnection();
            await connA.OpenAsync();
            await connB.OpenAsync();

            var lockA = new MigrationLock(connA, db, FastOptions());
            var lockB = new MigrationLock(connB, db, FastOptions());

            await lockA.AcquireAsync();

            // While A holds the lock, B's AcquireAsync should NOT return until A is released.
            var acquireB = lockB.AcquireAsync();
            var quickRace = await Task.WhenAny(acquireB, Task.Delay(800));
            quickRace.Should().NotBeSameAs(acquireB,
                "lock B must not be granted while A is still holding the lock");

            await lockA.DisposeAsync();
            await acquireB;     // now succeeds promptly
            await lockB.DisposeAsync();
        }
        finally
        {
            await ExecuteAsync(setup, $"DROP DATABASE IF EXISTS {db}");
        }
    }

    [Fact]
    public async Task Acquire_MaxRetriesExhausted_ThrowsInvalidOperationException()
    {
        await using var setup = _fixture.CreateConnection();
        await setup.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(setup, "lock_max");
        try
        {
            await using var connA = _fixture.CreateConnection();
            await using var connB = _fixture.CreateConnection();
            await connA.OpenAsync();
            await connB.OpenAsync();

            var lockA = new MigrationLock(connA, db, FastOptions());
            await lockA.AcquireAsync();

            try
            {
                var lockB = new MigrationLock(connB, db, FastOptions(maxRetries: 2));
                var act = async () => await lockB.AcquireAsync();

                (await act.Should().ThrowAsync<InvalidOperationException>())
                    .WithMessage("*Could not acquire migration lock*Another migration may be running*");
            }
            finally
            {
                await lockA.DisposeAsync();
            }
        }
        finally
        {
            await ExecuteAsync(setup, $"DROP DATABASE IF EXISTS {db}");
        }
    }

    [Fact]
    public async Task Dispose_AfterAcquire_AllowsImmediateReacquireOnDifferentConnection()
    {
        await using var setup = _fixture.CreateConnection();
        await setup.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(setup, "lock_reacq");
        try
        {
            await using var connA = _fixture.CreateConnection();
            await using var connB = _fixture.CreateConnection();
            await connA.OpenAsync();
            await connB.OpenAsync();

            var lockA = new MigrationLock(connA, db, FastOptions());
            await lockA.AcquireAsync();
            await lockA.DisposeAsync();

            // B on a different connection should not wait for any retries — the released row
            // means there's no live owner, so the first acquire attempt succeeds.
            var lockB = new MigrationLock(connB, db, FastOptions(maxRetries: 1));
            await lockB.AcquireAsync();
            await lockB.DisposeAsync();
        }
        finally
        {
            await ExecuteAsync(setup, $"DROP DATABASE IF EXISTS {db}");
        }
    }

    private static async Task ExecuteAsync(DbConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }
}
