using System.CommandLine;
using System.Reflection;
using CH.Toolkit.Migrations;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Migrations.Engine;
using CH.Toolkit.Migrations.Runner;

namespace CH.Toolkit.Cli.Commands;

internal static class MigrateCommand
{
    public static Command Create(Option<string?> connectionOption, Option<string?> databaseOption, Option<string?> clusterOption)
    {
        var assemblyOption = new Option<string?>("--assembly") { Description = "Path to assembly containing migrations" };
        var dryRunOption = new Option<bool>("--dry-run") { Description = "Preview SQL without executing" };
        var toOption = new Option<string?>("--to") { Description = "Run migrations up to and including this migration ID" };
        var allowDropTableOption = new Option<bool>("--allow-drop-table") { Description = "Allow DROP TABLE operations" };
        var allowDropColumnOption = new Option<bool>("--allow-drop-column") { Description = "Allow DROP COLUMN operations" };
        var allowTypeNarrowingOption = new Option<bool>("--allow-type-narrowing") { Description = "Allow type narrowing changes" };
        var allowDropViewOption = new Option<bool>("--allow-drop-view") { Description = "Allow DROP materialized view operations" };
        var allowDropDictionaryOption = new Option<bool>("--allow-drop-dictionary") { Description = "Allow DROP dictionary operations" };

        var cmd = new Command("migrate", "Apply pending migrations");
        cmd.Options.Add(assemblyOption);
        cmd.Options.Add(dryRunOption);
        cmd.Options.Add(toOption);
        cmd.Options.Add(allowDropTableOption);
        cmd.Options.Add(allowDropColumnOption);
        cmd.Options.Add(allowTypeNarrowingOption);
        cmd.Options.Add(allowDropViewOption);
        cmd.Options.Add(allowDropDictionaryOption);

        cmd.SetAction(async (parseResult, ct) =>
        {
            var connection = parseResult.GetValue(connectionOption);
            var database = parseResult.GetValue(databaseOption);
            var cluster = parseResult.GetValue(clusterOption);
            var assemblyPath = parseResult.GetValue(assemblyOption);
            var dryRun = parseResult.GetValue(dryRunOption);
            var toId = parseResult.GetValue(toOption);

            var safetyPolicy = new SafetyPolicy
            {
                AllowDropTable = parseResult.GetValue(allowDropTableOption),
                AllowDropColumn = parseResult.GetValue(allowDropColumnOption),
                AllowTypeNarrowing = parseResult.GetValue(allowTypeNarrowingOption),
                AllowDropMaterializedView = parseResult.GetValue(allowDropViewOption),
                AllowDropDictionary = parseResult.GetValue(allowDropDictionaryOption)
            };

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
                ClusterName = config.ClusterName,
                SafetyPolicy = safetyPolicy,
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

            // Filter to --to target if specified
            if (toId is not null)
            {
                var targetExists = migrations.Any(m => m.Id == toId);
                if (!targetExists)
                {
                    Console.Error.WriteLine($"Error: Migration ID '{toId}' not found in assembly");
                    return;
                }

                migrations = migrations
                    .OrderBy(m => m.Id)
                    .TakeWhile(m => string.Compare(m.Id, toId, StringComparison.Ordinal) <= 0)
                    .ToList();
            }

            Console.WriteLine($"Found {migrations.Count} migration(s)");

            if (dryRun)
            {
                var result = await engine.DryRunAsync(migrations, ct);

                if (result.ChecksumMismatches.Count > 0)
                {
                    Console.WriteLine("\nChecksum mismatches:");
                    foreach (var mismatch in result.ChecksumMismatches)
                        Console.WriteLine($"  [!] {mismatch.Id}: expected {mismatch.Expected}, got {mismatch.Actual}");
                }

                if (result.Steps.Count == 0)
                {
                    Console.WriteLine("\nNo pending migrations.");
                    return;
                }

                Console.WriteLine($"\nDry-run: {result.Steps.Count} pending migration(s)\n");
                foreach (var step in result.Steps)
                {
                    Console.WriteLine($"--- {step.MigrationId}: {step.MigrationName} ---");
                    foreach (var sql in step.SqlStatements)
                        Console.WriteLine(sql + ";");

                    if (step.BlockedOperations.Count > 0)
                    {
                        Console.WriteLine("  BLOCKED:");
                        foreach (var reason in step.BlockedOperations)
                            Console.WriteLine($"    - {reason}");
                    }
                    Console.WriteLine();
                }

                var blockedCount = result.Steps.Count(s => s.BlockedOperations.Count > 0);
                Console.WriteLine(blockedCount > 0
                    ? $"Dry-run complete. {result.Steps.Count} pending, {blockedCount} blocked by safety policy."
                    : $"Dry-run complete. {result.Steps.Count} pending migration(s) ready to apply.");
            }
            else
            {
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
            }
        });

        return cmd;
    }
}
