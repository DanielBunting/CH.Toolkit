using System.CommandLine;

namespace ClickHouseSharp.Cli.Commands;

internal static class InitCommand
{
    public static Command Create()
    {
        var connectionOption = new Option<string?>("--connection") { Description = "ClickHouse connection string" };
        var databaseOption = new Option<string>("--database") { Description = "Database name", DefaultValueFactory = _ => "default" };

        var cmd = new Command("init", "Initialize a new ClickHouseSharp project");
        cmd.Options.Add(connectionOption);
        cmd.Options.Add(databaseOption);

        cmd.SetAction(parseResult =>
        {
            var connection = parseResult.GetValue(connectionOption);
            var database = parseResult.GetValue(databaseOption)!;

            var config = new CliConfig
            {
                ConnectionString = connection,
                Database = database
            };

            config.Save();
            Console.WriteLine($"Created {CliConfig.DefaultFileName}");

            if (!Directory.Exists(config.MigrationsDir))
            {
                Directory.CreateDirectory(config.MigrationsDir);
                Console.WriteLine($"Created {config.MigrationsDir}/ directory");
            }

            Console.WriteLine("Initialization complete.");
        });

        return cmd;
    }
}
