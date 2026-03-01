using System.CommandLine;
using CH.Toolkit.Cli.Commands;

var connectionOption = new Option<string?>("--connection") { Description = "ClickHouse connection string" };
var databaseOption = new Option<string?>("--database") { Description = "Database name" };
var clusterOption = new Option<string?>("--cluster") { Description = "Cluster name for ON CLUSTER DDL" };

var rootCommand = new RootCommand("CH.Toolkit CLI — schema migrations for ClickHouse");
rootCommand.Options.Add(connectionOption);
rootCommand.Options.Add(databaseOption);
rootCommand.Options.Add(clusterOption);

rootCommand.Subcommands.Add(InitCommand.Create());
rootCommand.Subcommands.Add(AddMigrationCommand.Create(connectionOption, databaseOption, clusterOption));
rootCommand.Subcommands.Add(MigrateCommand.Create(connectionOption, databaseOption, clusterOption));
rootCommand.Subcommands.Add(StatusCommand.Create(connectionOption, databaseOption, clusterOption));
rootCommand.Subcommands.Add(HistoryCommand.Create(connectionOption, databaseOption, clusterOption));
rootCommand.Subcommands.Add(SqlCommand.Create(clusterOption));
rootCommand.Subcommands.Add(ScaffoldCommand.Create(connectionOption, databaseOption));

return await rootCommand.Parse(args).InvokeAsync();
