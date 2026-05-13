using System.Data.Common;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Migrations.Engine;
using CH.Toolkit.Schema;
using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Migrations.Tests.Engine;

/// <summary>
/// Unit-level coverage for <c>MigrationEngine</c>. The DB-dependent surface
/// (DiffAsync, MigrateAsync, GetPendingAsync) is exercised by
/// <c>CH.Toolkit.IntegrationTests/MigrationEngineTests</c> against Testcontainers
/// because the introspector + StepwiseMigrationRunner talk to a live ClickHouse.
/// This file pins the pure-compute surface: <c>GenerateMigration</c>.
/// </summary>
public sealed class MigrationEngineTests
{
    private static MigrationEngineOptions NewOptions(string? clusterName = null) =>
        new()
        {
            ConnectionString = "Host=localhost;Port=9000;",
            ConnectionFactory = new ThrowingConnectionFactory(),
            Database = "test_db",
            ClusterName = clusterName,
        };

    [Fact]
    public void GenerateMigration_EmptyOperations_ReturnsEmptyMigrationSet()
    {
        var engine = new MigrationEngine(NewOptions());

        var set = engine.GenerateMigration("Noop", []);

        set.Migrations.Should().BeEmpty();
        set.CombinedSqlPreview.Should().Contain("SQL Preview");
    }

    [Fact]
    public void GenerateMigration_SingleOp_ProducesOneMigrationWithExpectedShape()
    {
        var engine = new MigrationEngine(NewOptions());
        var op = new CreateTableOp(new TableSchema(
            "events",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"])));

        var set = engine.GenerateMigration("InitialSchema", [op]);

        set.Migrations.Should().ContainSingle();
        var m = set.Migrations[0];
        m.MigrationId.Should().MatchRegex(@"^\d{14}_001$");
        m.MigrationName.Should().Contain("InitialSchema").And.Contain("CreateEventsTable");
        m.FileName.Should().EndWith("_CreateEventsTable.cs");
        m.CSharpSource.Should().Contain("public class").And.Contain("MigrationBase");
        m.SqlPreview.Should().Contain("CREATE TABLE");
        m.SqlPreview.Should().Contain("events");
    }

    [Fact]
    public void GenerateMigration_MultipleOps_NumbersStepsSequentially()
    {
        var engine = new MigrationEngine(NewOptions());
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema("a",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("MergeTree", OrderBy: ["id"]))),
            new CreateTableOp(new TableSchema("b",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("MergeTree", OrderBy: ["id"]))),
            new AddColumnOp("a", new ColumnSchema("extra", new ChString())),
        };

        var set = engine.GenerateMigration("BatchedChanges", ops);

        set.Migrations.Should().HaveCount(3);
        set.Migrations[0].MigrationId.Should().EndWith("_001");
        set.Migrations[1].MigrationId.Should().EndWith("_002");
        set.Migrations[2].MigrationId.Should().EndWith("_003");

        // Each step's ID shares the base timestamp.
        var basePart = set.Migrations[0].MigrationId[..14];
        set.Migrations.Select(m => m.MigrationId[..14]).Should().AllBe(basePart);

        // Combined SQL preview contains all three statements in order. The renderer
        // backticks the database identifier ("default" is a reserved word in ClickHouse),
        // so we match on table names and the ALTER fragment, not the qualified name.
        var combined = set.CombinedSqlPreview;
        var aPos = combined.IndexOf(".a\n", StringComparison.Ordinal);
        var bPos = combined.IndexOf(".b\n", StringComparison.Ordinal);
        var addPos = combined.IndexOf("ADD COLUMN extra", StringComparison.Ordinal);
        aPos.Should().BeGreaterThan(0);
        bPos.Should().BeGreaterThan(aPos);
        addPos.Should().BeGreaterThan(bPos);
    }

    [Fact]
    public void GenerateMigration_ClusterName_PropagatesToRenderedSql()
    {
        var engine = new MigrationEngine(NewOptions(clusterName: "prod_cluster"));
        var op = new CreateTableOp(new TableSchema(
            "t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"])));

        var set = engine.GenerateMigration("Cluster", [op]);

        set.Migrations[0].SqlPreview.Should().Contain("ON CLUSTER 'prod_cluster'");
    }

    [Fact]
    public void GenerateMigration_NoClusterName_OmitsOnClause()
    {
        var engine = new MigrationEngine(NewOptions());
        var op = new CreateTableOp(new TableSchema(
            "t",
            [new ColumnSchema("id", new ChUInt64())],
            new EngineSchema("MergeTree", OrderBy: ["id"])));

        var set = engine.GenerateMigration("NoCluster", [op]);

        set.Migrations[0].SqlPreview.Should().NotContain("ON CLUSTER");
    }

    [Fact]
    public void GenerateMigration_TimestampReflectsCurrentUtcDate()
    {
        var before = DateTime.UtcNow.AddSeconds(-5);
        var engine = new MigrationEngine(NewOptions());

        var set = engine.GenerateMigration("X",
            [new CreateTableOp(new TableSchema("t",
                [new ColumnSchema("id", new ChUInt64())],
                new EngineSchema("MergeTree", OrderBy: ["id"])))]);

        var after = DateTime.UtcNow.AddSeconds(5);
        var stamp = set.Migrations[0].MigrationId[..14];
        DateTime.TryParseExact(stamp, "yyyyMMddHHmmss",
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
            out var parsed).Should().BeTrue();
        parsed.Should().BeOnOrAfter(before).And.BeOnOrBefore(after);
    }

    [Fact]
    public void Constructor_DefaultOptions_DoesNotThrow()
    {
        var act = () => new MigrationEngine(NewOptions());
        act.Should().NotThrow();
    }

    /// <summary>
    /// Connection factory used to construct the engine. GenerateMigration never opens a
    /// connection, so this throws to catch any accidental DB access in unit tests.
    /// </summary>
    private sealed class ThrowingConnectionFactory : IDbConnectionFactory
    {
        public DbConnection CreateConnection(string connectionString) =>
            throw new InvalidOperationException(
                "Unit tests must not open a database connection.");
    }
}
