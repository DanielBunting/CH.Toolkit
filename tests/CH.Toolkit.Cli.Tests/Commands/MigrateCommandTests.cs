using System.CommandLine;
using CH.Toolkit.Cli;
using FluentAssertions;
using Xunit;

namespace CH.Toolkit.Cli.Tests.Commands;

[Collection("CliCommands")]
public class MigrateCommandTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _originalDir;

    public MigrateCommandTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"clickhouse_migrate_test_{Guid.NewGuid():N}");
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
    public async Task MigrateCommand_NoConnectionString_PrintsError()
    {
        var stderr = new StringWriter();
        Console.SetError(stderr);

        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = CH.Toolkit.Cli.Commands.MigrateCommand.Create(connectionOption, databaseOption, clusterOption);
        await cmd.Parse("").InvokeAsync();

        stderr.ToString().Should().Contain("No connection string");
    }

    [Fact]
    public async Task MigrateCommand_NoAssembly_PrintsError()
    {
        var configPath = Path.Combine(_tempDir, CliConfig.DefaultFileName);
        var config = new CliConfig { ConnectionString = "Host=localhost;Port=8123" };
        config.Save(configPath);

        var stderr = new StringWriter();
        Console.SetError(stderr);

        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = CH.Toolkit.Cli.Commands.MigrateCommand.Create(connectionOption, databaseOption, clusterOption);
        await cmd.Parse("").InvokeAsync();

        stderr.ToString().Should().Contain("--assembly is required");
    }

    [Fact]
    public void MigrateCommand_AssemblyOption_ParsesSuccessfully()
    {
        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = CH.Toolkit.Cli.Commands.MigrateCommand.Create(connectionOption, databaseOption, clusterOption);
        var result = cmd.Parse("--assembly my-migrations.dll");

        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void MigrateCommand_DryRunOption_ParsesSuccessfully()
    {
        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = CH.Toolkit.Cli.Commands.MigrateCommand.Create(connectionOption, databaseOption, clusterOption);
        var result = cmd.Parse("--assembly my-migrations.dll --dry-run");

        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void MigrateCommand_ToOption_ParsesSuccessfully()
    {
        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = CH.Toolkit.Cli.Commands.MigrateCommand.Create(connectionOption, databaseOption, clusterOption);
        var result = cmd.Parse("--assembly my-migrations.dll --to 20240101120000");

        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void MigrateCommand_SafetyPolicyFlags_ParseSuccessfully()
    {
        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = CH.Toolkit.Cli.Commands.MigrateCommand.Create(connectionOption, databaseOption, clusterOption);
        var result = cmd.Parse("--assembly my-migrations.dll --allow-drop-table --allow-drop-column --allow-type-narrowing --allow-drop-view --allow-drop-dictionary");

        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void MigrateCommand_DryRunWithToAndSafetyFlags_ParsesSuccessfully()
    {
        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = CH.Toolkit.Cli.Commands.MigrateCommand.Create(connectionOption, databaseOption, clusterOption);
        var result = cmd.Parse("--assembly my-migrations.dll --dry-run --to 20240101120000 --allow-drop-table");

        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public async Task MigrateCommand_ConnectionFromConfig_NoConnectionError()
    {
        // Create a config file with a connection string
        var configPath = Path.Combine(_tempDir, CliConfig.DefaultFileName);
        var config = new CliConfig { ConnectionString = "Host=localhost;Port=8123", Database = "testdb" };
        config.Save(configPath);

        var stderr = new StringWriter();
        Console.SetError(stderr);

        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = CH.Toolkit.Cli.Commands.MigrateCommand.Create(connectionOption, databaseOption, clusterOption);
        await cmd.Parse("").InvokeAsync();

        // Should get "assembly required" error, not "No connection string"
        stderr.ToString().Should().NotContain("No connection string");
        stderr.ToString().Should().Contain("--assembly is required");
    }
}
