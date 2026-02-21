namespace ClickHouseSharp.Migrations.Engine;

public sealed record GeneratedMigration(
    string CSharpSource,
    string SqlPreview,
    string MigrationId,
    string MigrationName,
    string FileName = ""
);

public sealed record GeneratedMigrationSet(
    IReadOnlyList<GeneratedMigration> Migrations,
    string CombinedSqlPreview
);
