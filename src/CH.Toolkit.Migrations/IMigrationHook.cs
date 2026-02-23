using CH.Toolkit.Migrations.Runner;

namespace CH.Toolkit.Migrations;

public interface IMigrationHook
{
    Task BeforeMigrationAsync(MigrationBase migration, CancellationToken ct) => Task.CompletedTask;
    Task AfterMigrationAsync(MigrationBase migration, bool success, CancellationToken ct) => Task.CompletedTask;
    Task BeforeAllAsync(IReadOnlyList<MigrationBase> pending, CancellationToken ct) => Task.CompletedTask;
    Task AfterAllAsync(MigrationResult result, CancellationToken ct) => Task.CompletedTask;
}
