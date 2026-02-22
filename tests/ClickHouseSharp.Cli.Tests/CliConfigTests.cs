using ClickHouseSharp.Cli;
using FluentAssertions;
using Xunit;

namespace ClickHouseSharp.Cli.Tests;

public class CliConfigTests : IDisposable
{
    private readonly string _tempDir;

    public CliConfigTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"clickhouse_cli_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }

    [Fact]
    public void CliConfig_LoadsFromFile()
    {
        var path = Path.Combine(_tempDir, "clickhouse-sharp.json");
        File.WriteAllText(path, """
        {
            "connectionString": "Host=myhost;Port=8123",
            "database": "mydb",
            "migrationsDir": "MyMigrations"
        }
        """);

        var config = CliConfig.Load(path);

        config.ConnectionString.Should().Be("Host=myhost;Port=8123");
        config.Database.Should().Be("mydb");
        config.MigrationsDir.Should().Be("MyMigrations");
    }

    [Fact]
    public void CliConfig_SavesFile()
    {
        var path = Path.Combine(_tempDir, "test-config.json");
        var config = new CliConfig
        {
            ConnectionString = "Host=localhost;Port=8123",
            Database = "testdb"
        };

        config.Save(path);

        File.Exists(path).Should().BeTrue();
        var loaded = CliConfig.Load(path);
        loaded.ConnectionString.Should().Be("Host=localhost;Port=8123");
        loaded.Database.Should().Be("testdb");
    }

    [Fact]
    public void CliConfig_CliOverridesConfig()
    {
        var config = new CliConfig
        {
            ConnectionString = "Host=original;Port=8123",
            Database = "original_db"
        };

        config.WithCliOverrides("Host=override;Port=9000", "override_db", "my_cluster");

        config.ConnectionString.Should().Be("Host=override;Port=9000");
        config.Database.Should().Be("override_db");
        config.ClusterName.Should().Be("my_cluster");
    }

    [Fact]
    public void CliConfig_CliOverrides_NullDoesNotOverride()
    {
        var config = new CliConfig
        {
            ConnectionString = "Host=original;Port=8123",
            Database = "original_db"
        };

        config.WithCliOverrides(null, null, null);

        config.ConnectionString.Should().Be("Host=original;Port=8123");
        config.Database.Should().Be("original_db");
    }

    [Fact]
    public void CliConfig_Load_MissingFile_ReturnsDefaults()
    {
        var config = CliConfig.Load(Path.Combine(_tempDir, "nonexistent.json"));

        config.ConnectionString.Should().BeNull();
        config.Database.Should().Be("default");
        config.MigrationsDir.Should().Be("Migrations");
    }

    [Fact]
    public void CliConfig_Load_EmptyJsonObject_ReturnsDefaults()
    {
        var path = Path.Combine(_tempDir, "empty.json");
        File.WriteAllText(path, "{}");

        var config = CliConfig.Load(path);

        config.ConnectionString.Should().BeNull();
        config.Database.Should().Be("default");
        config.MigrationsDir.Should().Be("Migrations");
        config.ClusterName.Should().BeNull();
    }

    [Fact]
    public void CliConfig_Load_PartialJson_FillsOnlySpecifiedFields()
    {
        var path = Path.Combine(_tempDir, "partial.json");
        File.WriteAllText(path, """
        {
            "database": "analytics"
        }
        """);

        var config = CliConfig.Load(path);

        config.ConnectionString.Should().BeNull();
        config.Database.Should().Be("analytics");
        config.MigrationsDir.Should().Be("Migrations");
    }

    [Fact]
    public void CliConfig_WithCliOverrides_PartialOverride_PreservesOtherFields()
    {
        var config = new CliConfig
        {
            ConnectionString = "Host=original;Port=8123",
            Database = "original_db",
            ClusterName = "cluster1"
        };

        config.WithCliOverrides(null, "new_db", null);

        config.ConnectionString.Should().Be("Host=original;Port=8123");
        config.Database.Should().Be("new_db");
        config.ClusterName.Should().Be("cluster1");
    }

    [Fact]
    public void CliConfig_WithCliOverrides_ReturnsSameInstance()
    {
        var config = new CliConfig
        {
            ConnectionString = "Host=localhost;Port=8123"
        };

        var returned = config.WithCliOverrides("Host=other;Port=9000", null, null);

        returned.Should().BeSameAs(config);
    }

    [Fact]
    public void CliConfig_SaveAndLoad_AllFields_Roundtrip()
    {
        var path = Path.Combine(_tempDir, "roundtrip.json");
        var config = new CliConfig
        {
            ConnectionString = "Host=myhost;Port=9000",
            Database = "analytics",
            MigrationsDir = "DbMigrations",
            ClusterName = "my_cluster"
        };

        config.Save(path);

        var loaded = CliConfig.Load(path);
        loaded.ConnectionString.Should().Be("Host=myhost;Port=9000");
        loaded.Database.Should().Be("analytics");
        loaded.MigrationsDir.Should().Be("DbMigrations");
        loaded.ClusterName.Should().Be("my_cluster");
    }

    [Fact]
    public void CliConfig_Save_NullConnectionString_OmitsFromJson()
    {
        var path = Path.Combine(_tempDir, "nullconn.json");
        var config = new CliConfig
        {
            Database = "testdb"
        };

        config.Save(path);

        var json = File.ReadAllText(path);
        json.Should().NotContain("connectionString");
        json.Should().Contain("database");
    }

    [Fact]
    public void CliConfig_DefaultFileName_IsExpected()
    {
        CliConfig.DefaultFileName.Should().Be("clickhouse-sharp.json");
    }
}
