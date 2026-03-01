namespace CH.Toolkit.Migrations.Runner;

public sealed record AppliedMigration(
    string Id,
    string Name,
    string Checksum,
    DateTime AppliedAt
);
