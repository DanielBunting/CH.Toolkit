using System.CommandLine;
using CH.Toolkit.Cli;
using FluentAssertions;
using Xunit;

namespace CH.Toolkit.Cli.Tests.Commands;

[Collection("CliCommands")]
public class HistoryCommandTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _originalDir;

    public HistoryCommandTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"clickhouse_history_test_{Guid.NewGuid():N}");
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
    public async Task HistoryCommand_NoConnectionString_PrintsError()
    {
        var stderr = new StringWriter();
        Console.SetError(stderr);

        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = CH.Toolkit.Cli.Commands.HistoryCommand.Create(connectionOption, databaseOption, clusterOption);
        await cmd.Parse("").InvokeAsync();

        stderr.ToString().Should().Contain("No connection string");
    }

    [Fact]
    public void HistoryCommand_HasNoAssemblyOption()
    {
        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = CH.Toolkit.Cli.Commands.HistoryCommand.Create(connectionOption, databaseOption, clusterOption);

        cmd.Options.Should().NotContain(o => o.Name == "assembly");
    }

    [Fact]
    public void HistoryCommand_ParsesSuccessfully()
    {
        var connectionOption = new Option<string?>("--connection");
        var databaseOption = new Option<string?>("--database");
        var clusterOption = new Option<string?>("--cluster");

        var cmd = CH.Toolkit.Cli.Commands.HistoryCommand.Create(connectionOption, databaseOption, clusterOption);
        var result = cmd.Parse("");

        result.Errors.Should().BeEmpty();
    }
}
