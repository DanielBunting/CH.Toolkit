namespace ClickHouseSharp.Migrations.Runner;

internal sealed record AppliedMigration(
    string Id,
    string Name,
    string Checksum,
    DateTime AppliedAt
);
