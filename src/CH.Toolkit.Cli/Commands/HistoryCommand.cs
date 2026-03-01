using System.CommandLine;
using CH.Toolkit.Migrations.Engine;

namespace CH.Toolkit.Cli.Commands;

internal static class HistoryCommand
{
    public static Command Create(Option<string?> connectionOption, Option<string?> databaseOption, Option<string?> clusterOption)
    {
        var cmd = new Command("history", "Show previously applied migrations");

        cmd.SetAction(async (parseResult, ct) =>
        {
            var connection = parseResult.GetValue(connectionOption);
            var database = parseResult.GetValue(databaseOption);
            var cluster = parseResult.GetValue(clusterOption);

            var config = CliConfig.Load().WithCliOverrides(connection, database, cluster);

            if (string.IsNullOrEmpty(config.ConnectionString))
            {
                Console.Error.WriteLine("Error: No connection string. Use --connection or set in ch-toolkit.json");
                return;
            }

            var engine = new MigrationEngine(new MigrationEngineOptions
            {
                ConnectionString = config.ConnectionString,
                ConnectionFactory = new ClickHouseConnectionFactory(),
                Database = config.Database,
                ClusterName = config.ClusterName
            });

            var applied = await engine.GetAppliedAsync(ct);

            if (applied.Count == 0)
            {
                Console.WriteLine("No migrations have been applied.");
                return;
            }

            Console.WriteLine($"Applied migrations ({applied.Count}):");
            foreach (var migration in applied)
                Console.WriteLine($"  {migration.Id}: {migration.Name} (applied {migration.AppliedAt:yyyy-MM-dd HH:mm:ss} UTC)");
        });

        return cmd;
    }
}
