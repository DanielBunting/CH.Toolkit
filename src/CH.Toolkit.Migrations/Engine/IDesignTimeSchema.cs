using CH.Toolkit.Schema;

namespace CH.Toolkit.Migrations.Engine;

public interface IDesignTimeSchema
{
    DatabaseSchema CreateSchema();
}
