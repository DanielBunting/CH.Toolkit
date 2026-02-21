using ClickHouseSharp.Introspection;
using ClickHouseSharp.Modeling;
using ClickHouseSharp.Schema;
using ClickHouseSharp.Migrations;
using ClickHouseSharp.Migrations.Diff;
using ClickHouseSharp.Migrations.Engine;
using ClickHouseSharp.Migrations.Runner;
using FluentAssertions;

namespace ClickHouseSharp.IntegrationTests;

[Collection("ClickHouse")]
public class DictionaryIntegrationTests
{
    private readonly ClickHouseFixture _fixture;

    public DictionaryIntegrationTests(ClickHouseFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task SchemaIntrospector_IntrospectsDictionaries()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_dict_introspect_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            // Create source table
            await ExecuteAsync(conn, $"""
                CREATE TABLE {dbName}.country_source
                (
                    id UInt64,
                    name String,
                    code String
                )
                ENGINE = MergeTree()
                ORDER BY (id)
                """);

            // Insert test data
            await ExecuteAsync(conn, $"""
                INSERT INTO {dbName}.country_source VALUES (1, 'United States', 'US'), (2, 'United Kingdom', 'UK')
                """);

            // Create dictionary
            await ExecuteAsync(conn, $"""
                CREATE DICTIONARY {dbName}.country_dict
                (
                    id UInt64,
                    name String,
                    code String
                )
                PRIMARY KEY id
                SOURCE(CLICKHOUSE(HOST 'localhost' PORT '9000' DB '{dbName}' TABLE 'country_source'))
                LAYOUT(FLAT())
                LIFETIME(MIN 0 MAX 300)
                """);

            var introspector = new SchemaIntrospector(conn);
            var schema = await introspector.IntrospectAsync(dbName);

            schema.Dictionaries.Should().HaveCount(1);
            var dict = schema.Dictionaries[0];
            dict.Name.Should().Be("country_dict");
            dict.PrimaryKeys.Should().Contain("id");
            dict.Attributes.Should().Contain(a => a.Name == "name");
            dict.Attributes.Should().Contain(a => a.Name == "code");
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    private class CreateSourceAndDictMigration : MigrationBase
    {
        public override string Id => "20260219010";
        public override string Name => "CreateSourceAndDict";

        public override void Up(MigrationBuilder builder)
        {
            builder.CreateTable("country_source", table => table
                .Column("id", "UInt64")
                .Column("name", "String")
                .Column("code", "String")
                .MergeTree()
                .OrderBy("id")
            );

            builder.CreateDictionary("country_dict", d => d
                .PrimaryKey("id")
                .Attribute("name", "String")
                .Attribute("code", "String")
                .SourceClickHouse("default", "country_source")
                .Flat()
                .Lifetime(0, 300)
            );
        }

        public override void Down(MigrationBuilder builder)
        {
            builder.DropDictionary("country_dict");
            builder.DropTable("country_source");
        }
    }

    private class DropDictMigration : MigrationBase
    {
        public override string Id => "20260219011";
        public override string Name => "DropDict";

        public override void Up(MigrationBuilder builder)
        {
            builder.DropDictionary("country_dict");
        }

        public override void Down(MigrationBuilder builder)
        {
            builder.CreateDictionary("country_dict", d => d
                .PrimaryKey("id")
                .Attribute("name", "String")
                .Attribute("code", "String")
                .SourceClickHouse("default", "country_source")
                .Flat()
                .Lifetime(0, 300)
            );
        }
    }

    [Fact]
    public async Task MigrationEngine_CreateAndDropDictionary()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_dict_migrate_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            var engine = new MigrationEngine(new MigrationEngineOptions
            {
                ConnectionString = _fixture.ConnectionString,
                ConnectionFactory = _fixture.ConnectionFactory,
                Database = dbName,
                SafetyPolicy = new SafetyPolicy { AllowDropDictionary = true },
                LockOptions = new MigrationLockOptions
                {
                    PostInsertDelay = TimeSpan.FromMilliseconds(500),
                    HeartbeatInterval = TimeSpan.FromSeconds(5)
                }
            });

            // Create source table + dictionary
            var result = await engine.MigrateAsync([new CreateSourceAndDictMigration()]);
            result.Success.Should().BeTrue();

            // Verify dictionary exists
            var introspector = new SchemaIntrospector(conn);
            var schema = await introspector.IntrospectAsync(dbName);
            schema.Dictionaries.Should().ContainSingle(d => d.Name == "country_dict");

            // Drop dictionary
            var result2 = await engine.MigrateAsync([new CreateSourceAndDictMigration(), new DropDictMigration()]);
            result2.Success.Should().BeTrue();

            // Verify dictionary is gone
            var schema2 = await introspector.IntrospectAsync(dbName);
            schema2.Dictionaries.Should().BeEmpty();
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    [Fact]
    public async Task MigrationEngine_Diff_DetectsDictionaryChanges()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();

        var dbName = $"test_dict_diff_{Guid.NewGuid():N}"[..40];
        await ExecuteAsync(conn, $"CREATE DATABASE {dbName}");
        try
        {
            // Create source table and dictionary manually
            await ExecuteAsync(conn, $"""
                CREATE TABLE {dbName}.product_source
                (
                    product_id UInt64,
                    name String,
                    price Float64
                )
                ENGINE = MergeTree()
                ORDER BY (product_id)
                """);

            await ExecuteAsync(conn, $"""
                CREATE DICTIONARY {dbName}.product_dict
                (
                    product_id UInt64,
                    name String,
                    price Float64
                )
                PRIMARY KEY product_id
                SOURCE(CLICKHOUSE(HOST 'localhost' PORT '9000' DB '{dbName}' TABLE 'product_source'))
                LAYOUT(HASHED())
                LIFETIME(MIN 60 MAX 120)
                """);

            var engine = new MigrationEngine(new MigrationEngineOptions
            {
                ConnectionString = _fixture.ConnectionString,
                ConnectionFactory = _fixture.ConnectionFactory,
                Database = dbName,
                LockOptions = new MigrationLockOptions
                {
                    PostInsertDelay = TimeSpan.FromMilliseconds(500),
                    HeartbeatInterval = TimeSpan.FromSeconds(5)
                }
            });

            // Define desired schema with a DIFFERENT layout
            var desired = new SchemaBuilder()
                .Table<ProductSource>("product_source")
                    .MergeTree()
                    .OrderBy(e => e.ProductId)
                .Dictionary("product_dict")
                    .PrimaryKey("product_id")
                    .Attribute("name", "String")
                    .Attribute("price", "Float64")
                    .SourceClickHouse(dbName, "product_source")
                    .Cache(50000)
                    .Lifetime(60, 120)
                .Build(dbName);

            var ops = await engine.DiffAsync(desired);

            // Should detect the dictionary change (layout changed from HASHED to CACHE)
            ops.Should().Contain(op => op is CreateDictionaryOp);
        }
        finally
        {
            await ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {dbName}");
        }
    }

    private static async Task ExecuteAsync(System.Data.Common.DbConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }
}

// ReSharper disable All
#pragma warning disable CS8618

class ProductSource
{
    public ulong ProductId { get; set; }
    public string Name { get; set; }
    public double Price { get; set; }
}

#pragma warning restore CS8618
// ReSharper restore All
