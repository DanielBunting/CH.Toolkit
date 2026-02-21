using System.CommandLine;
using ClickHouse.Driver.ADO;
using ClickHouseSharp.Introspection;
using ClickHouseSharp.Schema.CodeGen;

namespace ClickHouseSharp.Cli.Commands;

internal static class ScaffoldCommand
{
    public static Command Create(Option<string?> connectionOption, Option<string?> databaseOption)
    {
        var outputOption = new Option<string>("--output") { Description = "Output directory", DefaultValueFactory = _ => "Generated" };
        var namespaceOption = new Option<string>("--namespace") { Description = "Namespace for generated classes", DefaultValueFactory = _ => "Generated" };
        var schemaBuilderOption = new Option<bool>("--schema-builder") { Description = "Generate SchemaBuilder configuration", DefaultValueFactory = _ => false };

        var cmd = new Command("scaffold", "Generate POCOs from existing database schema");
        cmd.Options.Add(outputOption);
        cmd.Options.Add(namespaceOption);
        cmd.Options.Add(schemaBuilderOption);

        cmd.SetAction(async (parseResult, ct) =>
        {
            var connection = parseResult.GetValue(connectionOption);
            var database = parseResult.GetValue(databaseOption);
            var output = parseResult.GetValue(outputOption)!;
            var ns = parseResult.GetValue(namespaceOption)!;
            var genBuilder = parseResult.GetValue(schemaBuilderOption);

            var config = CliConfig.Load().WithCliOverrides(connection, database, null);

            if (string.IsNullOrEmpty(config.ConnectionString))
            {
                Console.Error.WriteLine("Error: No connection string. Use --connection or set in clickhouse-sharp.json");
                return;
            }

            await using var conn = new ClickHouseConnection(config.ConnectionString);
            await conn.OpenAsync(ct);

            var introspector = new SchemaIntrospector(conn);
            var schema = await introspector.IntrospectAsync(config.Database, ct: ct);

            Console.WriteLine($"Introspected {schema.Tables.Count} table(s) from '{config.Database}'");

            var generator = new ScaffoldGenerator();
            var result = generator.Generate(schema, new ScaffoldOptions(ns, genBuilder));

            if (!Directory.Exists(output))
                Directory.CreateDirectory(output);

            foreach (var file in result.Files)
            {
                var path = Path.Combine(output, file.FileName);
                File.WriteAllText(path, file.Content);
                Console.WriteLine($"  Written: {path}");
            }

            Console.WriteLine($"\nScaffolded {result.Files.Count} file(s) to {output}/");
        });

        return cmd;
    }
}
