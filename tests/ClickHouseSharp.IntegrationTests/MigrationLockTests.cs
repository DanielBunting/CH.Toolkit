using ClickHouseSharp.Migrations.Runner;
using FluentAssertions;

namespace ClickHouseSharp.IntegrationTests;

[Collection("ClickHouse")]
public class MigrationLockTests
{
    private readonly ClickHouseFixture _fixture;

    public MigrationLockTests(ClickHouseFixture fixture) => _fixture = fixture;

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

    private static async Task ExecuteAsync(System.Data.Common.DbConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }
}
