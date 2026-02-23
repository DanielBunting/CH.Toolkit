using CH.Toolkit.Migrations.Diff;

namespace CH.Toolkit.Migrations;

public interface ICustomOperationHandler
{
    bool CanHandle(SchemaOperation operation);
    IReadOnlyList<string> CompileSql(SchemaOperation operation, string database);
}
