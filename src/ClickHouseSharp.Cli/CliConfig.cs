using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClickHouseSharp.Cli;

public sealed class CliConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public const string DefaultFileName = "clickhouse-sharp.json";

    [JsonPropertyName("connectionString")]
    public string? ConnectionString { get; set; }

    [JsonPropertyName("database")]
    public string Database { get; set; } = "default";

    [JsonPropertyName("migrationsDir")]
    public string MigrationsDir { get; set; } = "Migrations";

    [JsonPropertyName("clusterName")]
    public string? ClusterName { get; set; }

    public static CliConfig Load(string? configPath = null)
    {
        var path = configPath ?? DefaultFileName;
        if (!File.Exists(path))
            return new CliConfig();

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<CliConfig>(json, JsonOptions) ?? new CliConfig();
    }

    public void Save(string? configPath = null)
    {
        var path = configPath ?? DefaultFileName;
        var json = JsonSerializer.Serialize(this, JsonOptions);
        File.WriteAllText(path, json);
    }

    public CliConfig WithCliOverrides(string? connectionString, string? database, string? clusterName)
    {
        if (connectionString is not null) ConnectionString = connectionString;
        if (database is not null) Database = database;
        if (clusterName is not null) ClusterName = clusterName;
        return this;
    }
}
