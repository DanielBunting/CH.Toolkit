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

    [Fact]
    public void SqlCommand_WithAssembly_ParsesSuccessfully()
    {
        var clusterOption = new Option<string?>("--cluster");
        var cmd = ClickHouseSharp.Cli.Commands.SqlCommand.Create(clusterOption);

        var result = cmd.Parse("--assembly my-assembly.dll");

        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void SqlCommand_WithAssemblyAndId_ParsesSuccessfully()
    {
        var clusterOption = new Option<string?>("--cluster");
        var cmd = ClickHouseSharp.Cli.Commands.SqlCommand.Create(clusterOption);

        var result = cmd.Parse("--assembly my-assembly.dll --id 20250101_InitialCreate");

        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void SqlCommand_WithCluster_ParsesViaRootCommand()
    {
        var clusterOption = new Option<string?>("--cluster");
        var cmd = ClickHouseSharp.Cli.Commands.SqlCommand.Create(clusterOption);

        // --cluster is a global option on the root command, not on sql itself
        var root = new RootCommand();
        root.Options.Add(clusterOption);
        root.Subcommands.Add(cmd);

        // Global options must appear before the subcommand
        var result = root.Parse("--cluster my_cluster sql --assembly my-assembly.dll");

        result.Errors.Should().BeEmpty();
    }
}
