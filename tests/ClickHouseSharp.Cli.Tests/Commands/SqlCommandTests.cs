using System.CommandLine;
using FluentAssertions;
using Xunit;

namespace ClickHouseSharp.Cli.Tests.Commands;

[Collection("CliCommands")]
public class SqlCommandTests
{
    [Fact]
    public void SqlCommand_NoAssembly_Fails()
    {
        var clusterOption = new Option<string?>("--cluster");
        var cmd = ClickHouseSharp.Cli.Commands.SqlCommand.Create(clusterOption);

        var result = cmd.Parse("");

        result.Errors.Should().Contain(e => e.Message.Contains("--assembly"));
    }
}
