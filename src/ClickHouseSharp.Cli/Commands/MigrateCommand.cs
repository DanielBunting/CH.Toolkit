using System.CommandLine;
using System.Reflection;
using ClickHouseSharp.Migrations;
using ClickHouseSharp.Migrations.Engine;
using ClickHouseSharp.Migrations.Runner;

namespace ClickHouseSharp.Cli.Commands;

internal static class MigrateCommand
{
    public static Command Create(Option<string?> connectionOption, Option<string?> databaseOption, Option<string?> clusterOption)
    {
        var assemblyOption = new Option<string?>("--assembly") { Description = "Path to assembly containing migrations" };

        var cmd = new Command("migrate", "Apply pending migrations");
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
                ClusterName = config.ClusterName,
                LockOptions = new MigrationLockOptions
                {
                    PostInsertDelay = TimeSpan.FromMilliseconds(500),
                    HeartbeatInterval = TimeSpan.FromSeconds(5)
                }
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

            Console.WriteLine($"Found {migrations.Count} migration(s)");
            var result = await engine.MigrateAsync(migrations, ct);

            foreach (var step in result.Steps)
            {
                var icon = step.Status switch
                {
                    StepStatus.Applied => "+",
                    StepStatus.Skipped => "-",
                    StepStatus.Failed => "!",
                    _ => "?"
                };
                Console.WriteLine($"  [{icon}] {step.MigrationId}: {step.MigrationName} ({step.Status})");
                if (step.Error is not null)
                    Console.WriteLine($"       Error: {step.Error}");
            }

            Console.WriteLine(result.Success
                ? $"\nMigration complete. Applied: {result.Applied.Count}, Skipped: {result.Skipped.Count}"
                : $"\nMigration failed: {result.Error}");
        });

        return cmd;
    }
}
