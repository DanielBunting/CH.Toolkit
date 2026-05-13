namespace CH.Toolkit.Migrations.Stepwise;

/// <summary>
/// A single migration operation that has been successfully applied and durably recorded.
/// One row per applied op in the <c>_chsharp_migration_steps</c> table.
/// </summary>
/// <param name="MigrationId">The migration this step belongs to.</param>
/// <param name="StepIndex">Zero-based index of the op within the migration's <c>Up()</c>.</param>
/// <param name="OpKind">CLR type name of the <see cref="Diff.SchemaOperation"/> (e.g. <c>"AddColumnOp"</c>).</param>
/// <param name="OpChecksum">SHA256 of the rendered SQL for this op. Used to detect post-apply edits.</param>
/// <param name="SqlPreview">First 500 chars of the rendered SQL, for human inspection.</param>
/// <param name="AppliedAt">Wall-clock time the op was applied.</param>
/// <param name="AppliedBy">Hostname/PID of the process that applied it, for audit.</param>
public sealed record AppliedStep(
    string MigrationId,
    int StepIndex,
    string OpKind,
    string OpChecksum,
    string SqlPreview,
    DateTime AppliedAt,
    string AppliedBy
);
