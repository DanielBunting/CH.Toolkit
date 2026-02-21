using System.CommandLine;
using System.Reflection;
using ClickHouseSharp.Migrations;
using ClickHouseSharp.Migrations.Engine;

namespace ClickHouseSharp.Cli.Commands;

internal static class StatusCommand
{
    public static Command Create(Option<string?> connectionOption, Option<string?> databaseOption, Option<string?> clusterOption)
    {
        var assemblyOption = new Option<string?>("--assembly") { Description = "Path to assembly containing migrations" };

        var cmd = new Command("status", "Show pending migrations");
        cmd.Options.Add(assemblyOption);

        cmd.SetAction(async (parseResult, ct) =>
        {
            var connection = parseResult.GetValue(connectionOption);
            var database = parseResult.GetValue(databaseOption);
            var cluster = parseResult.GetValue(clusterOption);
            var assemblyPath = parseResult.GetValue(assemblyOption);

            var config = CliConfig.Load().WithCliOverrides(connection, database, cluster);

            if (string.IsNullOrEmpty(config.ConnectionString))
            {
                Console.Error.WriteLine("Error: No connection string. Use --connection or set in clickhouse-sharp.json");
                return;
            }

            var engine = new MigrationEngine(new MigrationEngineOptions
            {
                ConnectionString = config.ConnectionString,
                ConnectionFactory = new ClickHouseConnectionFactory(),
                Database = config.Database,
                ClusterName = config.ClusterName
            });

            IReadOnlyList<MigrationBase> migrations;
            if (assemblyPath is not null)
            {
                var asm = Assembly.LoadFrom(assemblyPath);
                migrations = MigrationDiscovery.FromAssembly(asm);
            }
            else
            {
                Console.Error.WriteLine("Error: --assembly is required to discover migrations");
                return;
            }

            var pending = await engine.GetPendingAsync(migrations, ct);

            if (pending.Count == 0)
            {
                Console.WriteLine("No pending migrations.");
                return;
            }

            Console.WriteLine($"Pending migrations ({pending.Count}):");
            foreach (var info in pending)
                Console.WriteLine($"  {info.Id}: {info.Name}");
        });

        return cmd;
    }
}
