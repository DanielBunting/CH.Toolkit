using System.Data.Common;

namespace CH.Toolkit.Migrations.Engine;

public interface IDbConnectionFactory
{
    DbConnection CreateConnection(string connectionString);
}
