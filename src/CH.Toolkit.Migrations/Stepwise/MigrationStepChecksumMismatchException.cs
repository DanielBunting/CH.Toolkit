namespace CH.Toolkit.Migrations.Stepwise;

/// <summary>
/// Thrown when a migration step's rendered SQL no longer matches the checksum recorded for it
/// on a previous (partial) apply. Indicates the migration file was edited after a partial apply,
/// or that the renderer's output for this op type changed between toolkit versions.
/// </summary>
/// <remarks>
/// Resolution requires manual intervention. Inspect the actual database state, then either
/// (a) revert the migration source to its previously-applied form, or (b) clear the partial
/// step records with <c>DELETE FROM _chsharp_migration_steps WHERE migration_id = '...'</c>
/// and ensure the database state is consistent before re-running.
/// </remarks>
public sealed class MigrationStepChecksumMismatchException : Exception
{
    public string MigrationId { get; }
    public int StepIndex { get; }
    public string ExpectedChecksum { get; }
    public string ActualChecksum { get; }

    public MigrationStepChecksumMismatchException(
        string migrationId,
        int stepIndex,
        string expectedChecksum,
        string actualChecksum)
        : base(BuildMessage(migrationId, stepIndex, expectedChecksum, actualChecksum))
    {
        MigrationId = migrationId;
        StepIndex = stepIndex;
        ExpectedChecksum = expectedChecksum;
        ActualChecksum = actualChecksum;
    }

    private static string BuildMessage(string migrationId, int stepIndex, string expected, string actual) =>
        $"Migration '{migrationId}' step {stepIndex} was previously applied with SQL checksum " +
        $"{expected}, but the current code renders to checksum {actual}. The migration file appears " +
        "to have been edited after a partial apply. Inspect the database, then either revert the " +
        $"migration source or clear the partial step records: " +
        $"DELETE FROM _chsharp_migration_steps WHERE migration_id = '{migrationId}'";
}
