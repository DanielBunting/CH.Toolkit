using ClickHouseSharp.Migrations.Runner;

namespace ClickHouseSharp.Migrations;

public interface IMigrationHook
{
    Task BeforeMigrationAsync(MigrationBase migration, CancellationToken ct) => Task.CompletedTask;
    Task AfterMigrationAsync(MigrationBase migration, bool success, CancellationToken ct) => Task.CompletedTask;
    Task BeforeAllAsync(IReadOnlyList<MigrationBase> pending, CancellationToken ct) => Task.CompletedTask;
    Task AfterAllAsync(MigrationResult result, CancellationToken ct) => Task.CompletedTask;
}
