using ClickHouseSharp.Migrations;
using ClickHouseSharp.Migrations.Runner;
using FluentAssertions;

namespace ClickHouseSharp.IntegrationTests;

[Collection("ClickHouse")]
public class MigrationRunnerTests
{
    private readonly ClickHouseFixture _fixture;

    public MigrationRunnerTests(ClickHouseFixture fixture) => _fixture = fixture;

    private class CreateEventsMigration : MigrationBase
    {
        public override string Id => "20260218001";
        public override string Name => "CreateEvents";

        public override void Up(MigrationBuilder builder)
        {
            builder.CreateTable("events", table => table
                .Column("id", "UInt64")
                .Column("name", "String")
                .Column("ts", "DateTime")
                .MergeTree()
                .OrderBy("id")
            );
        }

        public override void Down(MigrationBuilder builder)
        {
            builder.DropTable("events");
        }
    }

    private class AddStatusColumnMigration : MigrationBase
    {
        public override string Id => "20260218002";
        public override string Name => "AddStatusColumn";

        public override void Up(MigrationBuilder builder)
        {
            builder.AddColumn("events", "status", "String");
        }

        public override void Down(MigrationBuilder builder)
        {
            builder.DropColumn("events", "status");
        }
    }

    [Fact]
    public async Task MigrateAsync_AppliesMigrations()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_runner_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            var historyStore = new MigrationHistoryStore(conn, dbName);
            var lockOptions = new MigrationLockOptions
            {
                PostInsertDelay = TimeSpan.FromMilliseconds(500),
                HeartbeatInterval = TimeSpan.FromSeconds(5)
            };
            var migrationLock = new MigrationLock(conn, dbName, lockOptions);
            var runner = new MigrationRunner(conn, historyStore, migrationLock,
                new MigrationRunnerOptions { Database = dbName });

            var result = await runner.MigrateAsync([new CreateEventsMigration()]);

            result.Success.Should().BeTrue();
            result.Applied.Should().HaveCount(1);
            result.Applied[0].Should().Be("20260218001");

            // Verify table exists
            var exists = await TableExistsAsync(conn, dbName, "events");
            exists.Should().BeTrue();

            // Verify history
            await Task.Delay(100);
            var applied = await historyStore.GetAppliedAsync();
            applied.Should().HaveCount(1);
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task MigrateAsync_SkipsAlreadyApplied()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_runner_skip_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            var historyStore = new MigrationHistoryStore(conn, dbName);
            var lockOptions = new MigrationLockOptions
            {
                PostInsertDelay = TimeSpan.FromMilliseconds(500),
                HeartbeatInterval = TimeSpan.FromSeconds(5)
            };

            // First run
            var lock1 = new MigrationLock(conn, dbName, lockOptions);
            var runner1 = new MigrationRunner(conn, historyStore, lock1,
                new MigrationRunnerOptions { Database = dbName });
            await runner1.MigrateAsync([new CreateEventsMigration()]);

            // Second run — should skip
            var lock2 = new MigrationLock(conn, dbName, lockOptions);
            var runner2 = new MigrationRunner(conn, historyStore, lock2,
                new MigrationRunnerOptions { Database = dbName });
            var result = await runner2.MigrateAsync([new CreateEventsMigration()]);

            result.Success.Should().BeTrue();
            result.Applied.Should().BeEmpty();
            result.Skipped.Should().HaveCount(1);
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task MigrateAsync_MultipleMigrations()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_runner_multi_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            var historyStore = new MigrationHistoryStore(conn, dbName);
            var lockOptions = new MigrationLockOptions
            {
                PostInsertDelay = TimeSpan.FromMilliseconds(500),
                HeartbeatInterval = TimeSpan.FromSeconds(5)
            };
            var migrationLock = new MigrationLock(conn, dbName, lockOptions);
            var runner = new MigrationRunner(conn, historyStore, migrationLock,
                new MigrationRunnerOptions { Database = dbName });

            var result = await runner.MigrateAsync([
                new CreateEventsMigration(),
                new AddStatusColumnMigration()
            ]);

            result.Success.Should().BeTrue();
            result.Applied.Should().HaveCount(2);
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task GetPendingAsync_ReturnsPending()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_runner_pend_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            var historyStore = new MigrationHistoryStore(conn, dbName);
            var lockOptions = new MigrationLockOptions
            {
                PostInsertDelay = TimeSpan.FromMilliseconds(500),
                HeartbeatInterval = TimeSpan.FromSeconds(5)
            };

            // Apply first migration
            var lock1 = new MigrationLock(conn, dbName, lockOptions);
            var runner1 = new MigrationRunner(conn, historyStore, lock1,
                new MigrationRunnerOptions { Database = dbName });
            await runner1.MigrateAsync([new CreateEventsMigration()]);

            // Check pending with both migrations
            var lock2 = new MigrationLock(conn, dbName, lockOptions);
            var runner2 = new MigrationRunner(conn, historyStore, lock2,
                new MigrationRunnerOptions { Database = dbName });
            var pending = await runner2.GetPendingAsync([
                new CreateEventsMigration(),
                new AddStatusColumnMigration()
            ]);

            pending.Should().HaveCount(1);
            pending[0].Id.Should().Be("20260218002");
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task MigrateAsync_StepResults_TrackAppliedAndSkipped()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_runner_steps_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            var historyStore = new MigrationHistoryStore(conn, dbName);
            var lockOptions = new MigrationLockOptions
            {
                PostInsertDelay = TimeSpan.FromMilliseconds(500),
                HeartbeatInterval = TimeSpan.FromSeconds(5)
            };

            // First run — apply one migration
            var lock1 = new MigrationLock(conn, dbName, lockOptions);
            var runner1 = new MigrationRunner(conn, historyStore, lock1,
                new MigrationRunnerOptions { Database = dbName });
            var result1 = await runner1.MigrateAsync([new CreateEventsMigration()]);

            result1.Steps.Should().HaveCount(1);
            result1.Steps[0].Status.Should().Be(StepStatus.Applied);
            result1.Steps[0].MigrationId.Should().Be("20260218001");

            // Second run — first should be skipped, second applied
            var lock2 = new MigrationLock(conn, dbName, lockOptions);
            var runner2 = new MigrationRunner(conn, historyStore, lock2,
                new MigrationRunnerOptions { Database = dbName });
            var result2 = await runner2.MigrateAsync([
                new CreateEventsMigration(),
                new AddStatusColumnMigration()
            ]);

            result2.Steps.Should().HaveCount(2);
            result2.Steps[0].Status.Should().Be(StepStatus.Skipped);
            result2.Steps[0].MigrationId.Should().Be("20260218001");
            result2.Steps[1].Status.Should().Be(StepStatus.Applied);
            result2.Steps[1].MigrationId.Should().Be("20260218002");
            result2.FailedStep.Should().BeNull();
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task MigrateAsync_FailedStep_ReportsDetail()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_runner_fail_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            var historyStore = new MigrationHistoryStore(conn, dbName);
            var lockOptions = new MigrationLockOptions
            {
                PostInsertDelay = TimeSpan.FromMilliseconds(500),
                HeartbeatInterval = TimeSpan.FromSeconds(5)
            };
            var migrationLock = new MigrationLock(conn, dbName, lockOptions);
            var runner = new MigrationRunner(conn, historyStore, migrationLock,
                new MigrationRunnerOptions { Database = dbName });

            // This migration tries to add a column to a non-existent table
            var result = await runner.MigrateAsync([new BadMigration()]);

            result.Success.Should().BeFalse();
            result.FailedStep.Should().NotBeNull();
            result.FailedStep!.MigrationId.Should().Be("20260218999");
            result.FailedStep.Status.Should().Be(StepStatus.Failed);
            result.FailedStep.Error.Should().NotBeNullOrEmpty();
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    private class BadMigration : MigrationBase
    {
        public override string Id => "20260218999";
        public override string Name => "BadMigration";

        public override void Up(MigrationBuilder builder)
        {
            builder.AddColumn("nonexistent_table", "col", "String");
        }

        public override void Down(MigrationBuilder builder)
        {
            builder.DropColumn("nonexistent_table", "col");
        }
    }

    private static async Task ExecuteAsync(System.Data.Common.DbConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<bool> TableExistsAsync(System.Data.Common.DbConnection conn, string db, string table)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT count() FROM system.tables WHERE database = '{db}' AND name = '{table}'";
        var result = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(result) > 0;
    }
}
