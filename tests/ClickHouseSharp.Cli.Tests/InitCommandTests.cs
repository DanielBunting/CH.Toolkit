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
}
