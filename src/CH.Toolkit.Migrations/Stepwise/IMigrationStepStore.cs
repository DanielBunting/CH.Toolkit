namespace CH.Toolkit.Migrations.Stepwise;

/// <summary>
/// Persists per-step migration progress in <c>_chsharp_migration_steps</c>. Abstracted so the
/// stepwise runner can be unit-tested with an in-memory fake without spinning up a real
/// ClickHouse container.
/// </summary>
internal interface IMigrationStepStore
{
    /// <summary>
    /// Ensures the backing table exists. Idempotent — safe to call on every run.
    /// </summary>
    Task InitializeAsync(CancellationToken ct);

    /// <summary>
    /// Returns every step previously applied for the supplied <paramref name="migrationId"/>,
    /// keyed by <see cref="AppliedStep.StepIndex"/>. Empty dictionary if no steps recorded yet.
    /// </summary>
    Task<IReadOnlyDictionary<int, AppliedStep>> GetAppliedStepsAsync(string migrationId, CancellationToken ct);

    /// <summary>
    /// Durably records that the supplied <paramref name="step"/> has been applied. Must be
    /// called only after the corresponding SQL has executed successfully.
    /// </summary>
    Task RecordAsync(AppliedStep step, CancellationToken ct);
}
