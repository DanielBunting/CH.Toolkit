using System.Data.Common;
using ClickHouse.Driver.ADO;
using ClickHouseSharp.Migrations.Engine;

namespace ClickHouseSharp.DependencyInjection;

internal sealed class ClickHouseConnectionFactory : IDbConnectionFactory
{
    public DbConnection CreateConnection(string connectionString) => new ClickHouseConnection(connectionString);
}
