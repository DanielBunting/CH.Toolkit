using ClickHouseSharp.DependencyInjection;
using ClickHouseSharp.Migrations.Engine;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace ClickHouseSharp.DependencyInjection.Tests;

public class MigrationHostedServiceTests
{
    [Fact]
    public void MigrationHostedService_IsRegistered_WhenAddMigrateOnStartupCalled()
    {
        var services = new ServiceCollection();
        services.AddClickHouseSharp("Host=localhost;Port=8123");
        services.AddClickHouseSharpMigrateOnStartup();

        var provider = services.BuildServiceProvider();
        var hostedServices = provider.GetServices<IHostedService>().ToList();

        hostedServices.Should().ContainSingle(s => s.GetType().Name == "MigrationHostedService");
    }

    [Fact]
    public async Task MigrationHostedService_StopAsync_CompletesImmediately()
    {
        var services = new ServiceCollection();
        services.AddClickHouseSharp("Host=localhost;Port=8123");
        services.AddClickHouseSharpMigrateOnStartup();

        var provider = services.BuildServiceProvider();
        var hostedService = provider.GetServices<IHostedService>()
            .Single(s => s.GetType().Name == "MigrationHostedService");

        var task = hostedService.StopAsync(CancellationToken.None);

        task.IsCompleted.Should().BeTrue();
        await task;
    }

    [Fact]
    public void MigrationHostedService_NotRegistered_WhenAddMigrateOnStartupNotCalled()
    {
        var services = new ServiceCollection();
        services.AddClickHouseSharp("Host=localhost;Port=8123");

        var provider = services.BuildServiceProvider();
        var hostedServices = provider.GetServices<IHostedService>().ToList();

        hostedServices.Should().NotContain(s => s.GetType().Name == "MigrationHostedService");
    }

    [Fact]
    public async Task MigrationHostedService_StopAsync_WithCancelledToken_CompletesImmediately()
    {
        var services = new ServiceCollection();
        services.AddClickHouseSharp("Host=localhost;Port=8123");
        services.AddClickHouseSharpMigrateOnStartup();

        var provider = services.BuildServiceProvider();
        var hostedService = provider.GetServices<IHostedService>()
            .Single(s => s.GetType().Name == "MigrationHostedService");

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var task = hostedService.StopAsync(cts.Token);

        task.IsCompleted.Should().BeTrue();
        await task;
    }
}
