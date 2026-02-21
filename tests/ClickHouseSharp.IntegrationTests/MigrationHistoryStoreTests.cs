using ClickHouseSharp.Migrations.Runner;
using FluentAssertions;

namespace ClickHouseSharp.IntegrationTests;

[Collection("ClickHouse")]
public class MigrationHistoryStoreTests
{
    private readonly ClickHouseFixture _fixture;

    public MigrationHistoryStoreTests(ClickHouseFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Initialize_CreatesTable()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_history_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            var store = new MigrationHistoryStore(conn, dbName);
            await store.InitializeAsync();

            // Should not throw on second call
            await store.InitializeAsync();

            var applied = await store.GetAppliedAsync();
            applied.Should().BeEmpty();
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task RecordAndGetApplied()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_history_rec_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            var store = new MigrationHistoryStore(conn, dbName);
            await store.InitializeAsync();

            var migration = new AppliedMigration("001", "InitialCreate", "abc123", DateTime.UtcNow);
            await store.RecordAsync(migration);

            // Small delay for ClickHouse to flush
            await Task.Delay(100);

            var applied = await store.GetAppliedAsync();
            applied.Should().HaveCount(1);
            applied[0].Id.Should().Be("001");
            applied[0].Name.Should().Be("InitialCreate");
            applied[0].Checksum.Should().Be("abc123");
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
