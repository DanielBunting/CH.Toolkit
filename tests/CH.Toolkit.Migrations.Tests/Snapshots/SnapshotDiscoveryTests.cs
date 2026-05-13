using CH.Toolkit.Migrations.Snapshots;
using CH.Toolkit.Schema;
using CH.Toolkit.Schema.Snapshots;
using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Migrations.Tests.Snapshots;

public class SnapshotDiscoveryTests
{
    // Nested concrete snapshot classes that the discovery scan will find. We use a synthetic
    // database name prefix ("test_discovery_") so we can filter the assembly scan results down
    // to just this test's fixtures and not accidentally include any concrete snapshots that
    // future test files might add.
    private const string Prefix = "test_discovery_";

    private static TableSchema MinimalTable(string name) =>
        new(name, [new ColumnSchema("id", new ChUInt64())], new EngineSchema("MergeTree", OrderBy: ["id"]));

    public sealed class SnapshotAlpha001 : SchemaSnapshot
    {
        public override string MigrationId => "001";
        public override string DatabaseName => Prefix + "alpha";
        protected override DatabaseSchema Build() => new(DatabaseName, [MinimalTable("a")]);
    }

    public sealed class SnapshotAlpha003 : SchemaSnapshot
    {
        public override string MigrationId => "003";
        public override string DatabaseName => Prefix + "alpha";
        protected override DatabaseSchema Build() => new(DatabaseName, [MinimalTable("a"), MinimalTable("b")]);
    }

    public sealed class SnapshotBeta002 : SchemaSnapshot
    {
        public override string MigrationId => "002";
        public override string DatabaseName => Prefix + "beta";
        protected override DatabaseSchema Build() => new(DatabaseName, [MinimalTable("c")]);
    }

    public sealed class SnapshotBeta005 : SchemaSnapshot
    {
        public override string MigrationId => "005";
        public override string DatabaseName => Prefix + "beta";
        protected override DatabaseSchema Build() => new(DatabaseName, [MinimalTable("c"), MinimalTable("d")]);
    }

    // Abstract subclass — must be skipped by FromAssembly.
    public abstract class SnapshotAbstractBase : SchemaSnapshot
    {
        public override string MigrationId => "999";
        public override string DatabaseName => Prefix + "should_not_appear";
    }

    private static List<SchemaSnapshot> DiscoverTestSnapshots() =>
        SnapshotDiscovery.FromAssembly(typeof(SnapshotDiscoveryTests).Assembly)
            .Where(s => s.DatabaseName.StartsWith(Prefix, StringComparison.Ordinal))
            .ToList();

    [Fact]
    public void FromAssembly_ReturnsAllConcreteSubclasses_OrderedByMigrationIdAscending()
    {
        var snapshots = DiscoverTestSnapshots();
        snapshots.Should().HaveCount(4);
        snapshots.Select(s => s.MigrationId).Should().ContainInOrder("001", "002", "003", "005");
    }

    [Fact]
    public void FromAssembly_SkipsAbstractClasses()
    {
        var all = SnapshotDiscovery.FromAssembly(typeof(SnapshotDiscoveryTests).Assembly);
        all.Should().NotContain(s => s is SnapshotAbstractBase);
    }

    [Fact]
    public void LatestPerDatabase_ReturnsHighestIdPerDatabaseName()
    {
        var latest = SnapshotDiscovery.LatestPerDatabase(typeof(SnapshotDiscoveryTests).Assembly);
        latest[Prefix + "alpha"].MigrationId.Should().Be("003");
        latest[Prefix + "beta"].MigrationId.Should().Be("005");
    }

    [Fact]
    public void LatestForDatabase_KnownDb_ReturnsLatest()
    {
        var snap = SnapshotDiscovery.LatestForDatabase(
            typeof(SnapshotDiscoveryTests).Assembly, Prefix + "alpha");
        snap.Should().NotBeNull();
        snap!.MigrationId.Should().Be("003");
    }

    [Fact]
    public void LatestForDatabase_UnknownDb_ReturnsNull()
    {
        SnapshotDiscovery.LatestForDatabase(
            typeof(SnapshotDiscoveryTests).Assembly, Prefix + "no_such_db")
            .Should().BeNull();
    }
}
