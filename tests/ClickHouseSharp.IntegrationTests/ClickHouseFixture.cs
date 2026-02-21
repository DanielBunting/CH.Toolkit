using System.Data.Common;
using ClickHouse.Driver.ADO;
using ClickHouseSharp.Migrations.Engine;
using Testcontainers.ClickHouse;

namespace ClickHouseSharp.IntegrationTests;

public class ClickHouseFixture : IAsyncLifetime
{
    private readonly ClickHouseContainer _container = new ClickHouseBuilder()
        .WithImage("clickhouse/clickhouse-server:25.3")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public IDbConnectionFactory ConnectionFactory { get; } = new ClickHouseConnectionFactory();

    public ClickHouseConnection CreateConnection() => new(ConnectionString);

    private sealed class ClickHouseConnectionFactory : IDbConnectionFactory
    {
        public DbConnection CreateConnection(string connectionString) => new ClickHouseConnection(connectionString);
    }

    public async Task InitializeAsync() => await _container.StartAsync();

    public async Task DisposeAsync() => await _container.DisposeAsync();
}

[CollectionDefinition("ClickHouse")]
public class ClickHouseCollection : ICollectionFixture<ClickHouseFixture>;
