using System.Data.Common;
using System.Reflection;
using ClickHouseSharp.Data;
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

    private sealed class TestClickHouseContext : ClickHouseContext
    {
        public TestClickHouseContext(ClickHouseContextOptions options) : base(options) { }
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

    [Fact]
    public void AddClickHouseSharp_CalledTwice_UsesFirstRegistration()
    {
        var services = new ServiceCollection();
        services.AddClickHouseSharp("Host=first;Port=8123", "first_db");
        services.AddClickHouseSharp("Host=second;Port=8123", "second_db");

        var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<MigrationEngineOptions>();

        options.ConnectionString.Should().Be("Host=first;Port=8123");
        options.Database.Should().Be("first_db");
    }

    [Fact]
    public void AddClickHouseSharp_WithAllParameters_ConfiguresOptionsCorrectly()
    {
        var factory = new FakeConnectionFactory();
        var services = new ServiceCollection();
        services.AddClickHouseSharp(
            "Host=myhost;Port=9000",
            database: "analytics",
            clusterName: "my_cluster",
            connectionFactory: factory);

        var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<MigrationEngineOptions>();

        options.ConnectionString.Should().Be("Host=myhost;Port=9000");
        options.Database.Should().Be("analytics");
        options.ClusterName.Should().Be("my_cluster");
        options.ConnectionFactory.Should().BeSameAs(factory);
    }

    [Fact]
    public void AddClickHouseSharp_WithConnectionString_DefaultsDatabaseToDefault()
    {
        var services = new ServiceCollection();
        services.AddClickHouseSharp("Host=localhost;Port=8123");

        var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<MigrationEngineOptions>();

        options.Database.Should().Be("default");
    }

    [Fact]
    public void AddClickHouseSharp_MigrationEngineIsSingleton()
    {
        var services = new ServiceCollection();
        services.AddClickHouseSharp("Host=localhost;Port=8123");

        var provider = services.BuildServiceProvider();
        var engine1 = provider.GetRequiredService<MigrationEngine>();
        var engine2 = provider.GetRequiredService<MigrationEngine>();

        engine1.Should().BeSameAs(engine2);
    }

    [Fact]
    public void AddClickHouseSharp_OptionsOverload_CalledTwice_UsesFirstRegistration()
    {
        var services = new ServiceCollection();
        services.AddClickHouseSharp(new MigrationEngineOptions
        {
            ConnectionString = "Host=first;Port=9000",
            ConnectionFactory = new FakeConnectionFactory(),
            Database = "first_db"
        });
        services.AddClickHouseSharp(new MigrationEngineOptions
        {
            ConnectionString = "Host=second;Port=9000",
            ConnectionFactory = new FakeConnectionFactory(),
            Database = "second_db"
        });

        var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<MigrationEngineOptions>();

        options.Database.Should().Be("first_db");
    }

    [Fact]
    public async Task AddClickHouseContext_RegistersContextOptionsAndContext()
    {
        var services = new ServiceCollection();
        services.AddClickHouseContext("Host=localhost;Port=8123", "mydb");

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateScope();

        var options = scope.ServiceProvider.GetService<ClickHouseContextOptions>();
        var context = scope.ServiceProvider.GetService<ClickHouseContext>();

        options.Should().NotBeNull();
        options!.ConnectionString.Should().Be("Host=localhost;Port=8123");
        options.Database.Should().Be("mydb");
        context.Should().NotBeNull();

        await (scope as IAsyncDisposable)!.DisposeAsync();
    }

    [Fact]
    public void AddClickHouseContext_DefaultsDatabaseToDefault()
    {
        var services = new ServiceCollection();
        services.AddClickHouseContext("Host=localhost;Port=8123");

        var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<ClickHouseContextOptions>();

        options.Database.Should().Be("default");
    }

    [Fact]
    public void AddClickHouseContext_CalledTwice_UsesFirstRegistration()
    {
        var services = new ServiceCollection();
        services.AddClickHouseContext("Host=first;Port=8123", "first_db");
        services.AddClickHouseContext("Host=second;Port=8123", "second_db");

        var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<ClickHouseContextOptions>();

        options.ConnectionString.Should().Be("Host=first;Port=8123");
        options.Database.Should().Be("first_db");
    }

    [Fact]
    public async Task AddClickHouseContext_ContextIsScopedNotSingleton()
    {
        var services = new ServiceCollection();
        services.AddClickHouseContext("Host=localhost;Port=8123");

        var provider = services.BuildServiceProvider();

        ClickHouseContext context1;
        ClickHouseContext context2;

        var scope1 = provider.CreateScope();
        context1 = scope1.ServiceProvider.GetRequiredService<ClickHouseContext>();
        await (scope1 as IAsyncDisposable)!.DisposeAsync();

        var scope2 = provider.CreateScope();
        context2 = scope2.ServiceProvider.GetRequiredService<ClickHouseContext>();
        await (scope2 as IAsyncDisposable)!.DisposeAsync();

        context1.Should().NotBeSameAs(context2);
    }

    [Fact]
    public async Task AddClickHouseContextGeneric_RegistersDerivedAndBaseContext()
    {
        var services = new ServiceCollection();
        services.AddClickHouseContext<TestClickHouseContext>(new ClickHouseContextOptions
        {
            ConnectionString = "Host=localhost;Port=8123",
            Database = "typed_db"
        });

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateScope();

        var derived = scope.ServiceProvider.GetService<TestClickHouseContext>();
        var baseCtx = scope.ServiceProvider.GetService<ClickHouseContext>();

        derived.Should().NotBeNull();
        baseCtx.Should().NotBeNull();
        baseCtx.Should().BeSameAs(derived);

        await (scope as IAsyncDisposable)!.DisposeAsync();
    }

    [Fact]
    public void AddClickHouseSharpMigrateOnStartup_WithExplicitAssembly_RegistersOptions()
    {
        var assembly = typeof(ServiceCollectionExtensionsTests).Assembly;
        var services = new ServiceCollection();
        services.AddClickHouseSharp("Host=localhost;Port=8123");
        services.AddClickHouseSharpMigrateOnStartup(migrationsAssembly: assembly);

        var provider = services.BuildServiceProvider();
        var hostedServices = provider.GetServices<IHostedService>().ToList();

        hostedServices.Should().ContainSingle(s => s.GetType().Name == "MigrationHostedService");
    }
}
