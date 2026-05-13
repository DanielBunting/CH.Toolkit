using CH.Toolkit.Migrations.CodeGen;
using CH.Toolkit.Migrations.Diff;
using CH.Toolkit.Schema;
using CH.Toolkit.Sql;
using CH.Toolkit.Types;

namespace CH.Toolkit.Migrations.Tests.CodeGen;

/// <summary>
/// Pins the generated C# output for representative <c>SchemaOperation</c> shapes.
/// The companion <c>MigrationCodeGeneratorRoslynTests</c> verifies the output compiles;
/// these snapshots make non-compilation-breaking output changes show up as diffs in PRs.
/// </summary>
public sealed class MigrationCodeGeneratorSnapshotTests
{
    private readonly MigrationCodeGenerator _generator = new();
    private const string Id = "20260513000000";

    [Fact]
    public Task GenerateCSharp_CreateTable_FullyConfigured()
    {
        var ops = new SchemaOperation[]
        {
            new CreateTableOp(new TableSchema(
                "user_events",
                [
                    new ColumnSchema("event_id", new ChUuid()),
                    new ColumnSchema("user_id", new ChUInt64()),
                    new ColumnSchema("event_type", new ChLowCardinality(new ChString())),
                    new ColumnSchema("created_at", new ChDateTime64(3),
                        Default: new ColumnDefault(ColumnDefaultKind.Default, "now64(3)")),
                    new ColumnSchema("payload", new ChString(), Codec: "ZSTD(3)"),
                ],
                new EngineSchema("MergeTree",
                    OrderBy: ["user_id", "created_at", "event_id"],
                    PartitionBy: ["toYYYYMM(created_at)"])))
        };
        return Verifier.Verify(_generator.GenerateCSharp("AddUserEvents", Id, ops));
    }

    [Fact]
    public Task GenerateCSharp_AddColumn()
    {
        var ops = new SchemaOperation[]
        {
            new AddColumnOp("user_events",
                new ColumnSchema("ip", new ChNullable(new ChString())))
        };
        return Verifier.Verify(_generator.GenerateCSharp("AddIpColumn", Id, ops));
    }

    [Fact]
    public Task GenerateCSharp_AlterColumn_TypeWidening()
    {
        var ops = new SchemaOperation[]
        {
            new AlterColumnOp("user_events",
                OldColumn: new ColumnSchema("count", new ChUInt32()),
                NewColumn: new ColumnSchema("count", new ChUInt64()))
        };
        return Verifier.Verify(_generator.GenerateCSharp("WidenCount", Id, ops));
    }

    [Fact]
    public Task GenerateCSharp_RenameColumn()
    {
        var ops = new SchemaOperation[]
        {
            new RenameColumnOp("user_events", "evt_type", "event_type")
        };
        return Verifier.Verify(_generator.GenerateCSharp("RenameEvtType", Id, ops));
    }

    [Fact]
    public Task GenerateCSharp_CreateMaterializedView_WithEngine()
    {
        var ops = new SchemaOperation[]
        {
            new CreateMaterializedViewOp(new MaterializedViewSchema(
                Name: "daily_event_counts",
                SelectQuery: "SELECT toDate(created_at) AS day, count() AS cnt FROM user_events GROUP BY day",
                Engine: new EngineSchema("SummingMergeTree", OrderBy: ["day"])))
        };
        return Verifier.Verify(_generator.GenerateCSharp("AddDailyCounts", Id, ops));
    }

    [Fact]
    public Task GenerateCSharp_AlterMaterializedView_OnlySelectChanged()
    {
        var oldView = new MaterializedViewSchema(
            Name: "daily_event_counts",
            SelectQuery: "SELECT toDate(created_at) AS day, count() AS cnt FROM user_events GROUP BY day",
            TargetTable: "daily_counts_target");
        var newView = oldView with
        {
            SelectQuery = "SELECT toDate(created_at) AS day, countDistinct(user_id) AS cnt FROM user_events GROUP BY day"
        };

        var ops = new SchemaOperation[]
        {
            new AlterMaterializedViewOp("daily_event_counts", oldView, newView)
        };
        return Verifier.Verify(_generator.GenerateCSharp("UpdateDailyQuery", Id, ops));
    }

    [Fact]
    public Task GenerateCSharp_CreateDictionary()
    {
        var ops = new SchemaOperation[]
        {
            new CreateDictionaryOp(new DictionarySchema(
                Name: "country_codes",
                PrimaryKeys: ["id"],
                Attributes: [
                    new DictionaryAttribute("code", new ChString()),
                    new DictionaryAttribute("name", new ChString(), DefaultExpression: "'unknown'"),
                ],
                Source: new DictionarySourceConfig("CLICKHOUSE", new Dictionary<string, string>
                {
                    ["DB"] = "ref", ["TABLE"] = "countries"
                }),
                Layout: new DictionaryLayout("HASHED"),
                Lifetime: new DictionaryLifetime(60, 300)))
        };
        return Verifier.Verify(_generator.GenerateCSharp("AddCountryCodes", Id, ops));
    }

    [Fact]
    public Task GenerateCSharp_RawSql()
    {
        var ops = new SchemaOperation[]
        {
            new RawSqlOp("OPTIMIZE TABLE user_events FINAL")
        };
        return Verifier.Verify(_generator.GenerateCSharp("OptimizeEvents", Id, ops));
    }
}
