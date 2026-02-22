using System.CommandLine;
using ClickHouseSharp.Cli;
using FluentAssertions;
using Xunit;

namespace ClickHouseSharp.Cli.Tests.Commands;

[Collection("CliCommands")]
public class AddMigrationCommandTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _originalDir;

    public AddMigrationCommandTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"clickhouse_addmig_test_{Guid.NewGuid():N}");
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
    public async Task AddMigrationCommand_NoConnectionString_PrintsError()
    {
        var stderr = new StringWriter();
        Console.SetError(stderr);

        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = ClickHouseSharp.Cli.Commands.AddMigrationCommand.Create(connectionOption, databaseOption, clusterOption);
        await cmd.Parse("TestMigration --assembly dummy.dll").InvokeAsync();

        stderr.ToString().Should().Contain("No connection string");
    }

    [Fact]
    public async Task AddMigrationCommand_AssemblyNotFound_PrintsError()
    {
        var configPath = Path.Combine(_tempDir, CliConfig.DefaultFileName);
        var config = new CliConfig { ConnectionString = "Host=localhost;Port=8123" };
        config.Save(configPath);

        var stderr = new StringWriter();
        Console.SetError(stderr);

        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = ClickHouseSharp.Cli.Commands.AddMigrationCommand.Create(connectionOption, databaseOption, clusterOption);
        await cmd.Parse("TestMigration --assembly nonexistent.dll").InvokeAsync();

        stderr.ToString().Should().Contain("Assembly not found");
    }

    [Fact]
    public async Task AddMigrationCommand_MissingAssemblyOption_Fails()
    {
        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = ClickHouseSharp.Cli.Commands.AddMigrationCommand.Create(connectionOption, databaseOption, clusterOption);
        var result = cmd.Parse("TestMigration");

        result.Errors.Should().Contain(e => e.Message.Contains("--assembly"));
    }

    [Fact]
    public void AddMigrationCommand_MissingNameArgument_Fails()
    {
        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = ClickHouseSharp.Cli.Commands.AddMigrationCommand.Create(connectionOption, databaseOption, clusterOption);
        var result = cmd.Parse("--assembly dummy.dll");

        result.Errors.Should().NotBeEmpty();
    }

    [Fact]
    public void AddMigrationCommand_WithNameAndAssembly_ParsesSuccessfully()
    {
        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = ClickHouseSharp.Cli.Commands.AddMigrationCommand.Create(connectionOption, databaseOption, clusterOption);
        var result = cmd.Parse("AddUsersTable --assembly myproject.dll");

        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public async Task AddMigrationCommand_ConnectionFromConfigFile_UsesConfigConnection()
    {
        var configPath = Path.Combine(_tempDir, CliConfig.DefaultFileName);
        var config = new CliConfig { ConnectionString = "Host=confighost;Port=8123" };
        config.Save(configPath);

        var stderr = new StringWriter();
        Console.SetError(stderr);

        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = ClickHouseSharp.Cli.Commands.AddMigrationCommand.Create(connectionOption, databaseOption, clusterOption);
        await cmd.Parse("TestMig --assembly nonexistent.dll").InvokeAsync();

        // Should NOT get "No connection string" error since config has one
        // Instead it should fail on "Assembly not found"
        stderr.ToString().Should().NotContain("No connection string");
        stderr.ToString().Should().Contain("Assembly not found");
    }
}
