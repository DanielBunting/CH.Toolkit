using ClickHouseSharp.Migrations.Diff;

namespace ClickHouseSharp.Migrations;

public interface ICustomOperationHandler
{
    bool CanHandle(SchemaOperation operation);
    IReadOnlyList<string> CompileSql(SchemaOperation operation, string database);
}
