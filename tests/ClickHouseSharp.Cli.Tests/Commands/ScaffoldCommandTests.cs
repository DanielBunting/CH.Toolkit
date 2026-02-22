using System.CommandLine;
using ClickHouseSharp.Cli;
using FluentAssertions;
using Xunit;

namespace ClickHouseSharp.Cli.Tests.Commands;

[Collection("CliCommands")]
public class ScaffoldCommandTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _originalDir;

    public ScaffoldCommandTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"clickhouse_scaffold_test_{Guid.NewGuid():N}");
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
    public async Task ScaffoldCommand_NoConnectionString_PrintsError()
    {
        var stderr = new StringWriter();
        Console.SetError(stderr);

        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");

        var cmd = ClickHouseSharp.Cli.Commands.ScaffoldCommand.Create(connectionOption, databaseOption);
        await cmd.Parse("").InvokeAsync();

        stderr.ToString().Should().Contain("No connection string");
    }

    [Fact]
    public async Task ScaffoldCommand_ConnectionFromConfig_NoErrorOnConnection()
    {
        // Create a config file with a connection string (will still fail
        // on actual connection, but should get past the "no connection" check)
        var configPath = Path.Combine(_tempDir, CliConfig.DefaultFileName);
        var config = new CliConfig { ConnectionString = "Host=localhost;Port=8123" };
        config.Save(configPath);

        var stderr = new StringWriter();
        Console.SetError(stderr);

        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");

        var cmd = ClickHouseSharp.Cli.Commands.ScaffoldCommand.Create(connectionOption, databaseOption);
        // This will fail trying to connect, but should NOT produce the
        // "No connection string" error
        try
        {
            await cmd.Parse("").InvokeAsync();
        }
        catch
        {
            // expected: connection to ClickHouse will fail
        }

        stderr.ToString().Should().NotContain("No connection string");
    }

    [Fact]
    public void ScaffoldCommand_OptionsAreParsed()
    {
        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");

        var cmd = ClickHouseSharp.Cli.Commands.ScaffoldCommand.Create(connectionOption, databaseOption);
        var result = cmd.Parse("--output MyOutput --namespace MyApp.Models --schema-builder");

        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ScaffoldCommand_HasExpectedOptions()
    {
        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");

        var cmd = ClickHouseSharp.Cli.Commands.ScaffoldCommand.Create(connectionOption, databaseOption);

        // Verify the command has the expected local options
        cmd.Options.Should().Contain(o => o.Name == "--output");
        cmd.Options.Should().Contain(o => o.Name == "--namespace");
        cmd.Options.Should().Contain(o => o.Name == "--schema-builder");
    }
}
