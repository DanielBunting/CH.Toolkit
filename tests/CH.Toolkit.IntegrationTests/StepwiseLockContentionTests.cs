using System.Data.Common;
using CH.Toolkit.Migrations;
using CH.Toolkit.Migrations.Runner;
using CH.Toolkit.Migrations.Stepwise;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// Exercises <see cref="MigrationLock"/> contention behaviour: concurrent runners must
/// serialize, and a stale lock from a crashed previous owner must be reclaimable.
/// </summary>
[Collection("ClickHouse")]
public class StepwiseLockContentionTests
{
    private readonly ClickHouseFixture _fixture;

    public StepwiseLockContentionTests(ClickHouseFixture fixture) => _fixture = fixture;

    private sealed class LambdaMigration : MigrationBase
    {
        private readonly string _id;
        private readonly string _name;
        private readonly Action<MigrationBuilder> _up;
        public LambdaMigration(string id, string name, Action<MigrationBuilder> up)
        { _id = id; _name = name; _up = up; }
        public override string Id => _id;
        public override string Name => _name;
        public override void Migrate(MigrationBuilder b) => _up(b);
    }

    /// <summary>
    /// Builds a runner with tight lock-retry options so contention tests run in seconds, not
    /// the 50s the defaults would give.
    /// </summary>
    private static StepwiseMigrationRunner BuildContendingRunner(DbConnection conn, string db)
    {
        var historyStore = new MigrationHistoryStore(conn, db);
        var lockOptions = new MigrationLockOptions
        {
            PostInsertDelay = TimeSpan.FromMilliseconds(300),
            HeartbeatInterval = TimeSpan.FromSeconds(5),
            RetryDelay = TimeSpan.FromMilliseconds(250),
            MaxRetries = 60
        };
        var migrationLock = new MigrationLock(conn, db, lockOptions);
        var executor = new DbConnectionSqlExecutor(conn);
        var stepStore = new MigrationStepStore(conn, db);
        return new StepwiseMigrationRunner(executor, stepStore, historyStore, migrationLock,
            new MigrationRunnerOptions { Database = db });
    }

    [Fact]
    public async Task Lock_TwoConcurrentRunners_SecondRetriesUntilFirstReleases()
    {
        // Set the DB up on a shared connection so both runners see the same lock table.
        await using var setup = _fixture.CreateConnection();
        await setup.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(setup, "lock_conc");

        try
        {
            // Two separate connections — one per concurrent runner. Each runner's MigrationLock
            // owns its own _ownerId, so identifying who wins the lock is unambiguous.
            await using var connA = _fixture.CreateConnection();
            await using var connB = _fixture.CreateConnection();
            await connA.OpenAsync();
            await connB.OpenAsync();

            var runnerA = BuildContendingRunner(connA, db);
            var runnerB = BuildContendingRunner(connB, db);

            // A holds the lock for ~2 seconds via SELECT sleep before doing a CreateTable.
            var migrationA = new LambdaMigration("001", "slow-a", b =>
            {
                b.Sql("SELECT sleep(2)");
                b.CreateTable("table_a", t => t.Column("id", "UInt64").MergeTree().OrderBy("id"));
            });
            // B runs a single quick CreateTable. It should retry-and-wait, then succeed.
            var migrationB = new LambdaMigration("002", "quick-b", b =>
                b.CreateTable("table_b", t => t.Column("id", "UInt64").MergeTree().OrderBy("id")));

            // Start A; wait a short moment so A definitely holds the lock; then start B in
            // parallel. B should block in the retry loop until A's finally block releases.
            var taskA = runnerA.MigrateAsync([migrationA]);
            await Task.Delay(200);
            var taskB = runnerB.MigrateAsync([migrationB]);

            var resultA = await taskA;
            var resultB = await taskB;

            resultA.Success.Should().BeTrue();
            resultB.Success.Should().BeTrue();

            // Both tables exist; both migration rows are in history.
            (await TestHelpers.TableExistsAsync(setup, db, "table_a")).Should().BeTrue();
            (await TestHelpers.TableExistsAsync(setup, db, "table_b")).Should().BeTrue();
            var history = await TestHelpers.ReadHistoryAsync(setup, db);
            history.Should().HaveCount(2);
            history.Select(h => h.Id).Should().Contain(["001", "002"]);
        }
        finally { await TestHelpers.ExecuteAsync(setup, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task Lock_StaleLockFromCrashedHeartbeat_IsReclaimedOnNextAcquire()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "lock_stale");
        try
        {
            // Create the lock table out-of-band (matches the schema in MigrationLock.cs:104).
            // Insert a row simulating a crashed previous owner: acquired_at recent enough to
            // survive the 15-min TTL, but heartbeat 5 minutes ago — older than the default
            // StalenessThreshold (2 minutes), so the next acquire should treat it as stale
            // and overwrite (ReplacingMergeTree on `version`).
            await TestHelpers.ExecuteAsync(conn, $"""
                CREATE TABLE {db}._chsharp_lock
                (
                    scope       String,
                    owner       String,
                    acquired_at DateTime DEFAULT now(),
                    heartbeat   DateTime DEFAULT now(),
                    released    UInt8 DEFAULT 0,
                    version     UInt64
                )
                ENGINE = ReplacingMergeTree(version)
                ORDER BY (scope)
                TTL acquired_at + INTERVAL 15 MINUTE DELETE
                SETTINGS index_granularity = 1
                """);
            await TestHelpers.ExecuteAsync(conn, $"""
                INSERT INTO {db}._chsharp_lock (scope, owner, acquired_at, heartbeat, released, version)
                VALUES ('migrations', 'crashed_process', now() - INTERVAL 1 MINUTE,
                        now() - INTERVAL 5 MINUTE, 0, 1)
                """);

            // A fresh runner must reclaim the stale lock and complete its migration.
            var runner = BuildContendingRunner(conn, db);
            var migration = new LambdaMigration("001", "reclaim", b =>
                b.CreateTable("after_stale", t => t.Column("id", "UInt64").MergeTree().OrderBy("id")));
            var result = await runner.MigrateAsync([migration]);

            result.Success.Should().BeTrue("a lock whose heartbeat is past the staleness threshold must be reclaimable");
            (await TestHelpers.TableExistsAsync(conn, db, "after_stale")).Should().BeTrue();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }
}
