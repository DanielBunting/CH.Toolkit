namespace ClickHouseSharp.Migrations.Diff;

public interface ISafetyRule
{
    IEnumerable<BlockedOperation> Evaluate(SchemaOperation operation);
}
