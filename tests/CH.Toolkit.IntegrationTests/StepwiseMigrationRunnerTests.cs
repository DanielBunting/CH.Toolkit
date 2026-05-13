using CH.Toolkit.Migrations;
using CH.Toolkit.Migrations.Runner;
using CH.Toolkit.Migrations.Stepwise;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// End-to-end integration tests for <see cref="StepwiseMigrationRunner"/> against a real
/// ClickHouse instance via Testcontainers. Mirrors the test cases the legacy
/// <c>MigrationRunner</c> had — proves the new runner is a drop-in behavioural replacement
/// for the happy-path scenarios. The stepwise-specific recovery scenarios are covered by
/// <see cref="StepwiseRecoveryTests"/>.
/// </summary>
[Collection("ClickHouse")]
public class StepwiseMigrationRunnerTests
{
    private readonly ClickHouseFixture _fixture;

    public StepwiseMigrationRunnerTests(ClickHouseFixture fixture) => _fixture = fixture;

    private class CreateEventsMigration : MigrationBase
    {
        public override string Id => "20260218001";
        public override string Name => "CreateEvents";

        public override void Migrate(MigrationBuilder builder)
        {
            builder.CreateTable("events", table => table
                .Column("id", "UInt64")
                .Column("name", "String")
                .Column("ts", "DateTime")
                .MergeTree()
                .OrderBy("id")
            );
        }
    }

    private class AddStatusColumnMigration : MigrationBase
    {
        public override string Id => "20260218002";
        public override string Name => "AddStatusColumn";

        public override void Migrate(MigrationBuilder builder)
        {
            builder.AddColumn("events", "status", "String");
        }
    }

    private static StepwiseMigrationRunner BuildRunner(
        System.Data.Common.DbConnection conn,
        string dbName,
        out MigrationHistoryStore historyStore)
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
        return new StepwiseMigrationRunner(
            executor, stepStore, historyStore, migrationLock,
            new MigrationRunnerOptions { Database = dbName });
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
            var runner = BuildRunner(conn, dbName, out var historyStore);

            var result = await runner.MigrateAsync([new CreateEventsMigration()]);

            result.Success.Should().BeTrue();
            result.Applied.Should().HaveCount(1);
            result.Applied[0].Should().Be("20260218001");

            var exists = await TableExistsAsync(conn, dbName, "events");
            exists.Should().BeTrue();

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
            var runner1 = BuildRunner(conn, dbName, out _);
            await runner1.MigrateAsync([new CreateEventsMigration()]);

            var runner2 = BuildRunner(conn, dbName, out _);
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
            var runner = BuildRunner(conn, dbName, out _);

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
            var runner1 = BuildRunner(conn, dbName, out _);
            await runner1.MigrateAsync([new CreateEventsMigration()]);

            var runner2 = BuildRunner(conn, dbName, out _);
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
            var runner1 = BuildRunner(conn, dbName, out _);
            var result1 = await runner1.MigrateAsync([new CreateEventsMigration()]);

            result1.Steps.Should().HaveCount(1);
            result1.Steps[0].Status.Should().Be(StepStatus.Applied);
            result1.Steps[0].MigrationId.Should().Be("20260218001");

            var runner2 = BuildRunner(conn, dbName, out _);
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
            var runner = BuildRunner(conn, dbName, out _);

            // This migration tries to add a column to a non-existent table. Even with
            // idempotent rendering (ADD COLUMN IF NOT EXISTS), the surrounding ALTER TABLE
            // still fails because the table itself doesn't exist.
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

        public override void Migrate(MigrationBuilder builder)
        {
            builder.AddColumn("nonexistent_table", "col", "String");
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
