using System.CommandLine;
using System.Reflection;
using System.Runtime.Loader;
using ClickHouse.Driver.ADO;
using ClickHouseSharp.Migrations.Engine;

namespace ClickHouseSharp.Cli.Commands;

internal static class AddMigrationCommand
{
    public static Command Create(Option<string?> connectionOption, Option<string?> databaseOption, Option<string?> clusterOption)
    {
        var nameArg = new Argument<string>("name") { Description = "Migration name" };
        var assemblyOption = new Option<string>("--assembly") { Description = "Path to the assembly containing IDesignTimeSchema implementation", Required = true };

        var cmd = new Command("add-migration", "Generate migration files from schema diff");
        cmd.Arguments.Add(nameArg);
        cmd.Options.Add(assemblyOption);

        cmd.SetAction(async (parseResult, ct) =>
        {
            var name = parseResult.GetValue(nameArg)!;
            var connection = parseResult.GetValue(connectionOption);
            var database = parseResult.GetValue(databaseOption);
            var cluster = parseResult.GetValue(clusterOption);
            var assemblyPath = parseResult.GetValue(assemblyOption)!;

            var config = CliConfig.Load().WithCliOverrides(connection, database, cluster);

            if (string.IsNullOrEmpty(config.ConnectionString))
            {
                Console.Error.WriteLine("Error: No connection string. Use --connection or set in clickhouse-sharp.json");
                return;
            }

            // Resolve assembly path
            var fullPath = Path.GetFullPath(assemblyPath);
            if (!File.Exists(fullPath))
            {
                Console.Error.WriteLine($"Error: Assembly not found at '{fullPath}'");
                return;
            }

            // Load assembly and find IDesignTimeSchema
            var loadContext = new AssemblyLoadContext("DesignTime", isCollectible: true);
            try
            {
                var assembly = loadContext.LoadFromAssemblyPath(fullPath);
                var schemaType = assembly.GetTypes()
                    .FirstOrDefault(t => !t.IsAbstract && typeof(IDesignTimeSchema).IsAssignableFrom(t));

                if (schemaType is null)
                {
                    Console.Error.WriteLine("Error: No IDesignTimeSchema implementation found in assembly.");
                    Console.Error.WriteLine("Implement ClickHouseSharp.Migrations.Engine.IDesignTimeSchema to define your desired schema.");
                    return;
                }

                var schemaInstance = (IDesignTimeSchema)Activator.CreateInstance(schemaType)!;
                var desiredSchema = schemaInstance.CreateSchema();

                Console.WriteLine($"Generating migration '{name}'...");

                // Create engine and diff
                var engine = new MigrationEngine(new MigrationEngineOptions
                {
                    ConnectionString = config.ConnectionString,
                    ConnectionFactory = new ClickHouseConnectionFactory(),
                    Database = config.Database,
                    ClusterName = config.ClusterName
                });

                var operations = await engine.DiffAsync(desiredSchema, ct);
                if (operations.Count == 0)
                {
                    Console.WriteLine("No changes detected.");
                    return;
                }

                Console.WriteLine($"Detected {operations.Count} schema change(s).");

                // Generate migration files
                var migrationSet = engine.GenerateMigration(name, operations);

                if (!Directory.Exists(config.MigrationsDir))
                    Directory.CreateDirectory(config.MigrationsDir);

                foreach (var migration in migrationSet.Migrations)
                {
                    var fileName = string.IsNullOrEmpty(migration.FileName)
                        ? $"{migration.MigrationId}_{migration.MigrationName}.cs"
                        : migration.FileName;
                    var filePath = Path.Combine(config.MigrationsDir, fileName);
                    File.WriteAllText(filePath, migration.CSharpSource);
                    Console.WriteLine($"  Written: {filePath}");
                }

                // Print SQL preview
                Console.WriteLine();
                Console.WriteLine("SQL Preview:");
                Console.WriteLine(migrationSet.CombinedSqlPreview);
                Console.WriteLine();
                Console.WriteLine($"Generated {migrationSet.Migrations.Count} migration file(s) in {config.MigrationsDir}/");
                Console.WriteLine("Use 'clickhouse-sharp migrate' to apply.");
            }
            finally
            {
                loadContext.Unload();
            }
        });

        return cmd;
    }
}
