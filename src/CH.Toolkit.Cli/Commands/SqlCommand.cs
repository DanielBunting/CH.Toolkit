using System.CommandLine;
using System.Reflection;
using CH.Toolkit.Migrations;
using CH.Toolkit.Migrations.CodeGen;
using CH.Toolkit.Migrations.Engine;
using CH.Toolkit.Schema;
using CH.Toolkit.Sql;

namespace CH.Toolkit.Cli.Commands;

internal static class SqlCommand
{
    public static Command Create(Option<string?> clusterOption)
    {
        var assemblyOption = new Option<string>("--assembly") { Description = "Path to assembly containing migrations", Required = true };
        var migrationIdOption = new Option<string?>("--id") { Description = "Migration ID to show SQL for (all if omitted)" };

        var cmd = new Command("sql", "Show SQL for a migration");
        cmd.Options.Add(assemblyOption);
        cmd.Options.Add(migrationIdOption);

        cmd.SetAction(parseResult =>
        {
            var assemblyPath = parseResult.GetValue(assemblyOption)!;
            var migrationId = parseResult.GetValue(migrationIdOption);
            var cluster = parseResult.GetValue(clusterOption);

            var config = CliConfig.Load().WithCliOverrides(null, null, cluster);
            var ddlOptions = new DdlOptions { ClusterName = config.ClusterName };
            var compiler = new DdlCompiler(ddlOptions);
            var renderer = new ClickHouseSqlRenderer();

            var asm = Assembly.LoadFrom(assemblyPath);
            var migrations = MigrationDiscovery.FromAssembly(asm);

            IEnumerable<MigrationBase> filtered = migrationId is not null
                ? migrations.Where(m => m.Id == migrationId)
                : migrations;

            foreach (var migration in filtered)
            {
                Console.WriteLine($"-- Migration: {migration.Id} ({migration.Name})");
                var builder = new MigrationBuilder();
                migration.Up(builder);

                foreach (var op in builder.Operations)
                {
                    var nodes = MigrationCodeGenerator.CompileOperation(op, compiler, config.Database);
                    foreach (var node in nodes)
                    {
                        Console.WriteLine(renderer.Render(node) + ";");
                    }
                }
                Console.WriteLine();
            }
        });

        return cmd;
    }
}
