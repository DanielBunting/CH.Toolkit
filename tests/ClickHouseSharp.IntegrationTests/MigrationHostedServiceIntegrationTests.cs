using ClickHouseSharp.DependencyInjection;
using ClickHouseSharp.Migrations;
using ClickHouseSharp.Migrations.Engine;
using ClickHouseSharp.Migrations.Runner;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace ClickHouseSharp.IntegrationTests;

[Collection("ClickHouse")]
public class MigrationHostedServiceIntegrationTests
{
    private readonly ClickHouseFixture _fixture;

    public MigrationHostedServiceIntegrationTests(ClickHouseFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task MigrationEngine_ResolvedFromDI_AppliesMigrations()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_hosted_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            // Wire up engine via DI (same as the hosted service would use)
            var services = new ServiceCollection();
            services.AddClickHouseSharp(new MigrationEngineOptions
            {
                ConnectionString = _fixture.ConnectionString,
                ConnectionFactory = _fixture.ConnectionFactory,
                Database = dbName,
                LockOptions = new MigrationLockOptions
                {
                    PostInsertDelay = TimeSpan.FromMilliseconds(500),
                    HeartbeatInterval = TimeSpan.FromSeconds(5)
                }
            });

            var provider = services.BuildServiceProvider();
            var engine = provider.GetRequiredService<MigrationEngine>();

            // Apply a single migration (simulating what hosted service does)
            var migration = new SimpleTestMigration();
            var result = await engine.MigrateAsync([migration]);
            result.Success.Should().BeTrue();
            result.Applied.Should().HaveCount(1);

            // Verify migration was applied by querying the history table
            await using var checkCmd = conn.CreateCommand();
            checkCmd.CommandText = $"SELECT count() FROM {dbName}._chsharp_migrations";
            var count = await checkCmd.ExecuteScalarAsync();
            Convert.ToInt64(count).Should().BeGreaterOrEqualTo(1);

            // Verify the table was actually created
            await using var tableCmd = conn.CreateCommand();
            tableCmd.CommandText = $"SELECT count() FROM system.tables WHERE database = '{dbName}' AND name = 'hosted_service_test'";
            var tableCount = await tableCmd.ExecuteScalarAsync();
            Convert.ToInt64(tableCount).Should().Be(1);
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public void MigrationHostedService_IsRegistered_ViaAddMigrateOnStartup()
    {
        var services = new ServiceCollection();
        services.AddClickHouseSharp(_fixture.ConnectionString);
        services.AddClickHouseSharpMigrateOnStartup();

        var provider = services.BuildServiceProvider();
        var hostedServices = provider.GetServices<IHostedService>().ToList();

        hostedServices.Should().ContainSingle(s => s.GetType().Name == "MigrationHostedService");
    }

    private class SimpleTestMigration : MigrationBase
    {
        public override string Id => "20260219001";
        public override string Name => "CreateHostedServiceTestTable";

        public override void Up(MigrationBuilder builder)
        {
            builder.CreateTable("hosted_service_test", table => table
                .Column("id", "UInt64")
                .Column("name", "String")
                .MergeTree()
                .OrderBy("id")
            );
        }

        public override void Down(MigrationBuilder builder)
        {
            builder.DropTable("hosted_service_test");
        }
    }

    private static async Task ExecuteAsync(System.Data.Common.DbConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }
}
