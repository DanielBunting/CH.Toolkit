using System.Data.Common;
using ClickHouseSharp.DependencyInjection;
using ClickHouseSharp.Migrations.Engine;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace ClickHouseSharp.DependencyInjection.Tests;

public class ServiceCollectionExtensionsTests
{
    private sealed class FakeConnectionFactory : IDbConnectionFactory
    {
        public DbConnection CreateConnection(string connectionString) =>
            throw new NotImplementedException("Not used in unit tests");
    }

    [Fact]
    public void AddClickHouseSharp_RegistersMigrationEngine()
    {
        var services = new ServiceCollection();
        services.AddClickHouseSharp("Host=localhost;Port=8123", "test");

        var provider = services.BuildServiceProvider();
        var engine = provider.GetService<MigrationEngine>();

        engine.Should().NotBeNull();
    }

    [Fact]
    public void AddClickHouseSharp_ConfiguresOptions()
    {
        var services = new ServiceCollection();
        services.AddClickHouseSharp(new MigrationEngineOptions
        {
            ConnectionString = "Host=myhost;Port=9000",
            ConnectionFactory = new FakeConnectionFactory(),
            Database = "mydb"
        });

        var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<MigrationEngineOptions>();

        options.ConnectionString.Should().Be("Host=myhost;Port=9000");
        options.Database.Should().Be("mydb");
    }

    [Fact]
    public void AddMigrateOnStartup_RegistersHostedService()
    {
        var services = new ServiceCollection();
        services.AddClickHouseSharp("Host=localhost;Port=8123");
        services.AddClickHouseSharpMigrateOnStartup();

        var provider = services.BuildServiceProvider();
        var hostedServices = provider.GetServices<IHostedService>();

        hostedServices.Should().ContainSingle(s => s.GetType().Name == "MigrationHostedService");
    }
}
