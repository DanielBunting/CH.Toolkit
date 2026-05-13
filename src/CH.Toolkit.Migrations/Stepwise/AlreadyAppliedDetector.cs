using CH.Toolkit.Migrations.Diff;

namespace CH.Toolkit.Migrations.Stepwise;

/// <summary>
/// Pattern-matches exception messages from the underlying ClickHouse client to detect the rare
/// case where a DDL operation succeeded on a previous run but the runner crashed before recording
/// the step. On retry, the same op would normally fail with "already exists" / "doesn't exist";
/// this detector lets the runner recognise that pattern and treat it as a successful resume.
/// </summary>
/// <remarks>
/// With idempotent rendering enabled this code path should rarely fire — the renderer emits
/// <c>IF [NOT] EXISTS</c> on every supported op so the re-execute is a free no-op. The detector
/// is a belt-and-braces safety net for the few op types where ClickHouse SQL has no <c>IF</c>
/// form, and for the race window between executing the SQL and writing the step record.
///
/// String matching is intentional: the detector lives in <c>Migrations</c> which doesn't take a
/// hard dependency on any specific ClickHouse driver, so we can't pattern-match by exception type.
/// The detector is conservative — unrecognised op types or unrecognised error messages return
/// <c>false</c>, propagating the original exception to the caller.
/// </remarks>
internal static class AlreadyAppliedDetector
{
    public static bool IsBenignAlreadyAppliedError(Exception ex, SchemaOperation op)
    {
        var msg = ex.Message ?? string.Empty;

        return op switch
        {
            CreateTableOp _              when ContainsAny(msg, "already exists") => true,
            CreateMaterializedViewOp _   when ContainsAny(msg, "already exists") => true,
            CreateDictionaryOp _         when ContainsAny(msg, "already exists") => true,
            AddColumnOp _                when ContainsAny(msg, "already exists") => true,
            AddIndexOp _                 when ContainsAny(msg, "already exists") => true,
            AddProjectionOp _            when ContainsAny(msg, "already exists") => true,

            DropTableOp _                when ContainsAny(msg, "doesn't exist", "does not exist", "Unknown table") => true,
            DropMaterializedViewOp _     when ContainsAny(msg, "doesn't exist", "does not exist", "Unknown table") => true,
            DropDictionaryOp _           when ContainsAny(msg, "doesn't exist", "does not exist") => true,
            DropColumnOp _               when ContainsAny(msg, "no such column", "There is no column", "Wrong column name", "doesn't exist") => true,
            DropIndexOp _                when ContainsAny(msg, "doesn't exist", "Cannot find") => true,
            DropProjectionOp _           when ContainsAny(msg, "doesn't exist", "Cannot find") => true,

            // RenameColumnOp gets a tiny bit of help: if the source column is gone, assume it
            // was already renamed on a previous attempt. ClickHouse has no IF form for RENAME.
            RenameColumnOp _             when ContainsAny(msg, "no such column", "There is no column", "Wrong column name", "doesn't exist") => true,

            _ => false
        };
    }

    private static bool ContainsAny(string s, params string[] patterns)
    {
        foreach (var p in patterns)
        {
            if (s.Contains(p, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
