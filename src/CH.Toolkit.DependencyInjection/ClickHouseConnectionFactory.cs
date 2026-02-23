using System.Data.Common;
using ClickHouse.Driver.ADO;
using CH.Toolkit.Migrations.Engine;

namespace CH.Toolkit.DependencyInjection;

internal sealed class ClickHouseConnectionFactory : IDbConnectionFactory
{
    public DbConnection CreateConnection(string connectionString) => new ClickHouseConnection(connectionString);
}
