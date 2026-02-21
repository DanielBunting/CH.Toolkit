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
}
