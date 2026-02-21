using System.CommandLine;
using ClickHouseSharp.Cli;
using FluentAssertions;
using Xunit;

namespace ClickHouseSharp.Cli.Tests.Commands;

[Collection("CliCommands")]
public class StatusCommandTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _originalDir;

    public StatusCommandTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"clickhouse_status_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _originalDir = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(_tempDir);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_originalDir);
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }

    [Fact]
    public async Task StatusCommand_NoConnectionString_PrintsError()
    {
        var stderr = new StringWriter();
        Console.SetError(stderr);

        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = ClickHouseSharp.Cli.Commands.StatusCommand.Create(connectionOption, databaseOption, clusterOption);
        await cmd.Parse("").InvokeAsync();

        stderr.ToString().Should().Contain("No connection string");
    }

    [Fact]
    public async Task StatusCommand_NoAssembly_PrintsError()
    {
        var configPath = Path.Combine(_tempDir, CliConfig.DefaultFileName);
        var config = new CliConfig { ConnectionString = "Host=localhost;Port=8123" };
        config.Save(configPath);

        var stderr = new StringWriter();
        Console.SetError(stderr);

        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = ClickHouseSharp.Cli.Commands.StatusCommand.Create(connectionOption, databaseOption, clusterOption);
        await cmd.Parse("").InvokeAsync();

        stderr.ToString().Should().Contain("--assembly is required");
    }
}
