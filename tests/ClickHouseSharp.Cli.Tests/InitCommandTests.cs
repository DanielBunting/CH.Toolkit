using System.CommandLine;
using ClickHouseSharp.Cli;
using FluentAssertions;
using Xunit;

namespace ClickHouseSharp.Cli.Tests;

[Collection("CliCommands")]
public class InitCommandTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _originalDir;

    public InitCommandTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"clickhouse_init_test_{Guid.NewGuid():N}");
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
    public void InitCommand_CreatesConfigFile()
    {
        var cmd = ClickHouseSharp.Cli.Commands.InitCommand.Create();
        cmd.Parse("").Invoke();

        File.Exists(Path.Combine(_tempDir, CliConfig.DefaultFileName)).Should().BeTrue();
    }

    [Fact]
    public void InitCommand_CreatesDirectory()
    {
        var cmd = ClickHouseSharp.Cli.Commands.InitCommand.Create();
        cmd.Parse("").Invoke();

        Directory.Exists(Path.Combine(_tempDir, "Migrations")).Should().BeTrue();
    }

    [Fact]
    public void InitCommand_WithConnectionAndDatabase_SavesConfig()
    {
        var cmd = ClickHouseSharp.Cli.Commands.InitCommand.Create();
        cmd.Parse("--connection Host=myhost;Port=9000 --database analytics").Invoke();

        var configPath = Path.Combine(_tempDir, CliConfig.DefaultFileName);
        File.Exists(configPath).Should().BeTrue();

        var config = CliConfig.Load(configPath);
        config.ConnectionString.Should().Be("Host=myhost;Port=9000");
        config.Database.Should().Be("analytics");
    }

    [Fact]
    public void InitCommand_ExistingMigrationsDir_DoesNotFail()
    {
        // Pre-create the Migrations directory
        Directory.CreateDirectory(Path.Combine(_tempDir, "Migrations"));

        var cmd = ClickHouseSharp.Cli.Commands.InitCommand.Create();
        var exitCode = cmd.Parse("").Invoke();

        exitCode.Should().Be(0);
        Directory.Exists(Path.Combine(_tempDir, "Migrations")).Should().BeTrue();
    }

    [Fact]
    public void InitCommand_DefaultDatabase_IsDefault()
    {
        var cmd = ClickHouseSharp.Cli.Commands.InitCommand.Create();
        cmd.Parse("").Invoke();

        var configPath = Path.Combine(_tempDir, CliConfig.DefaultFileName);
        var config = CliConfig.Load(configPath);
        config.Database.Should().Be("default");
    }
}
