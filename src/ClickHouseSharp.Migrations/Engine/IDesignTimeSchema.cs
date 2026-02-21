using ClickHouseSharp.Schema;

namespace ClickHouseSharp.Migrations.Engine;

public interface IDesignTimeSchema
{
    DatabaseSchema CreateSchema();
}
