namespace CH.Toolkit.Migrations.Diff;

public interface ISafetyRule
{
    IEnumerable<BlockedOperation> Evaluate(SchemaOperation operation);
}
