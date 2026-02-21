using System.Data.Common;

namespace ClickHouseSharp.Migrations.Engine;

public interface IDbConnectionFactory
{
    DbConnection CreateConnection(string connectionString);
}
