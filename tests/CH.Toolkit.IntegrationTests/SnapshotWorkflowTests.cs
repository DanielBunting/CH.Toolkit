using CH.Toolkit.Migrations;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Migrations.Engine;
using CH.Toolkit.Migrations.Runner;
using CH.Toolkit.Modeling;
using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using FluentAssertions;

namespace CH.Toolkit.IntegrationTests;

/// <summary>
/// End-to-end SchemaContext workflow against real ClickHouse: derive a typed schema → diff
/// against an empty database → apply → re-introspect and confirm convergence. Also exercises
/// incremental diffs (add table, add column) and idempotent-rendering double-execution.
/// </summary>
[Collection("ClickHouse")]
public class SnapshotWorkflowTests
{
    private readonly ClickHouseFixture _fixture;

    public SnapshotWorkflowTests(ClickHouseFixture fixture) => _fixture = fixture;

    // ── CLR domain models used by the typed schema ──────────────────────────
    public class TestEvent
    {
        public Guid EventId { get; set; }
        public ulong UserId { get; set; }
        public string Name { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }

    public class TestUser
    {
        public ulong UserId { get; set; }
        public string Email { get; set; } = "";
    }

    private sealed class BaselineAnalyticsSchema : SchemaContext
    {
        private readonly string _db;
        public BaselineAnalyticsSchema(string db) { _db = db; }
        public override string DatabaseName => _db;
        protected override void OnModelCreating(SchemaBuilder b) =>
            b.Table<TestEvent>("events")
                .MergeTree()
                .OrderBy(e => new { e.UserId, e.EventId });
    }

    private sealed class WithExtraTableSchema : SchemaContext
    {
        private readonly string _db;
        public WithExtraTableSchema(string db) { _db = db; }
        public override string DatabaseName => _db;
        protected override void OnModelCreating(SchemaBuilder b)
        {
            b.Table<TestEvent>("events")
                .MergeTree()
                .OrderBy(e => new { e.UserId, e.EventId });
            b.Table<TestUser>("users")
                .MergeTree()
                .OrderBy(u => u.UserId);
        }
    }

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

    private static LambdaMigration ApplyOpsMigration(string id, string name, IReadOnlyList<SchemaOperation> ops) =>
        new(id, name, b => { foreach (var op in ops) b.Custom(op); });

    /// <summary>
    /// Filters DropTableOps to only those targeting user-data tables — the diff naturally
    /// returns drops for the runner's bookkeeping tables (<c>_chsharp_*</c>) when comparing
    /// against a typed schema that doesn't declare them.
    /// </summary>
    private static IEnumerable<DropTableOp> UserTableDrops(IReadOnlyList<SchemaOperation> ops) =>
        ops.OfType<DropTableOp>().Where(d => !d.TableName.StartsWith("_chsharp_", StringComparison.Ordinal));

    private static MigrationEngine BuildEngine(ClickHouseFixture fixture, string db) =>
        new(new MigrationEngineOptions
        {
            ConnectionString = fixture.ConnectionString,
            ConnectionFactory = fixture.ConnectionFactory,
            Database = db,
            LockOptions = new MigrationLockOptions
            {
                PostInsertDelay = TimeSpan.FromMilliseconds(500),
                HeartbeatInterval = TimeSpan.FromSeconds(5)
            }
        });

    [Fact]
    public async Task SchemaContext_BuildSchema_Diff_Apply_ReintrospectAndDiff_IsEmpty()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "snap_round");
        try
        {
            var ctx = new BaselineAnalyticsSchema(db);
            var desired = ctx.BuildSchema();
            desired.Name.Should().Be(db);

            var engine = BuildEngine(_fixture, db);

            var ops1 = await engine.DiffAsync(desired);
            ops1.OfType<CreateTableOp>().Should().HaveCount(1);

            (await engine.MigrateAsync([ApplyOpsMigration("001", "init", ops1)]))
                .Success.Should().BeTrue();

            // Re-diff — for *our* declared tables, no structural ops should remain. The diff
            // does flag the migration bookkeeping tables (_chsharp_migrations, _chsharp_lock,
            // _chsharp_migration_steps) as "drop me" because the typed schema doesn't declare
            // them; we filter those out, since they're a known artifact of the runner itself.
            var ops2 = await engine.DiffAsync(desired);
            ops2.OfType<CreateTableOp>().Should().BeEmpty();
            UserTableDrops(ops2).Should().BeEmpty();
            ops2.OfType<AddColumnOp>().Should().BeEmpty();
            ops2.OfType<DropColumnOp>().Should().BeEmpty();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task SchemaContext_AddTable_GeneratesAddTableOnlyDiff()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "snap_addt");
        try
        {
            var engine = BuildEngine(_fixture, db);

            // v1: just events table.
            var v1 = new BaselineAnalyticsSchema(db).BuildSchema();
            var ops1 = await engine.DiffAsync(v1);
            (await engine.MigrateAsync([ApplyOpsMigration("001", "init", ops1)]))
                .Success.Should().BeTrue();

            // v2: events + users.
            var v2 = new WithExtraTableSchema(db).BuildSchema();
            var ops2 = await engine.DiffAsync(v2);

            ops2.OfType<CreateTableOp>().Should().ContainSingle()
                .Which.Table.Name.Should().Be("users");
            UserTableDrops(ops2).Should().BeEmpty();
            ops2.OfType<DropColumnOp>().Should().BeEmpty();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task SchemaContext_AddColumn_GeneratesAddColumnOnlyDiff()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "snap_addc");
        try
        {
            var engine = BuildEngine(_fixture, db);

            // Create an `events` table with a subset of columns directly via DDL so the diff
            // identifies the missing columns from the typed schema as additions.
            await TestHelpers.ExecuteAsync(conn,
                $"CREATE TABLE {db}.events (event_id UUID, user_id UInt64) ENGINE = MergeTree() ORDER BY (user_id, event_id)");

            var desired = new BaselineAnalyticsSchema(db).BuildSchema();
            var ops = await engine.DiffAsync(desired);

            // The diff should add the two missing columns (name, created_at) and no destructive
            // ops should appear.
            ops.OfType<AddColumnOp>().Should().HaveCountGreaterThanOrEqualTo(1);
            UserTableDrops(ops).Should().BeEmpty();
            ops.OfType<DropColumnOp>().Should().BeEmpty();
            ops.OfType<CreateTableOp>().Should().BeEmpty();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }

    [Fact]
    public async Task IdempotentRender_ReapplyingSameMigrationSql_NoErrors()
    {
        await using var conn = _fixture.CreateConnection();
        await conn.OpenAsync();
        var db = await TestHelpers.CreateUniqueDatabaseAsync(conn, "snap_idem");
        try
        {
            // Compile the CreateTableOp directly with Idempotent=true rendering, then execute
            // the produced SQL twice via raw ADO.NET. With IF NOT EXISTS the second execution
            // is a no-op rather than a duplicate-table error.
            var desired = new BaselineAnalyticsSchema(db).BuildSchema();
            var diffs = new SchemaDiffer().Diff(desired, new DatabaseSchema(db, []));
            var compiler = new CH.Toolkit.Schema.DdlCompiler(new DdlOptions());
            var renderer = new ClickHouseSqlRenderer(new ClickHouseRendererOptions { Idempotent = true });
            var createOp = diffs.OfType<CreateTableOp>().Single();
            var node = compiler.CompileCreateTable(createOp.Table, db);
            var sql = renderer.Render(node);

            sql.Should().Contain("IF NOT EXISTS");

            await TestHelpers.ExecuteAsync(conn, sql);
            // Second execution must not throw — proves idempotent rendering protects re-runs.
            await TestHelpers.ExecuteAsync(conn, sql);

            (await TestHelpers.TableExistsAsync(conn, db, "events")).Should().BeTrue();
        }
        finally { await TestHelpers.ExecuteAsync(conn, $"DROP DATABASE IF EXISTS {db}"); }
    }
}
