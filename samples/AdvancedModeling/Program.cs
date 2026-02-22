using AdvancedModeling;
using ClickHouseSharp.Modeling;
using ClickHouseSharp.Schema;
using ClickHouseSharp.Sql;
using ClickHouseSharp.Types;

const string database = "analytics";
var renderer = new ClickHouseSqlRenderer();
var compiler = new DdlCompiler();

// ═══════════════════════════════════════════════════════════
// 1. MergeTree with full column customization
//    LowCardinality, Codec, DateTime64, Decimal, Default, TTL
// ═══════════════════════════════════════════════════════════

var schema1 = new SchemaBuilder()
    .Table<WebEvent>("web_events")
        .MergeTree()
        .OrderBy(e => new { e.EventDate, e.Url })
        .PartitionByMonth(e => e.EventDate)
        // Column: high-precision timestamp with timezone
        .Column(e => e.Timestamp).DateTime64(3, "UTC").Codec("DoubleDelta, ZSTD(3)").Table
        // Column: LowCardinality string for low-distinct-value columns
        .Column(e => e.Country).LowCardinalityString().Comment("ISO 3166-1 alpha-2 code").Table
        .Column(e => e.Browser).LowCardinalityString().Table
        // Column: compression codec for large string data
        .Column(e => e.UserAgent).Codec("ZSTD(3)").Table
        .Column(e => e.Url).Codec("ZSTD(1)").Table
        // Column: Decimal with explicit precision
        .Column(e => e.Revenue).Decimal(18, 6).Table
        // Column: Default expression
        .Column(e => e.EventDate).Default("toDate(timestamp)").Table
        // Column: TTL on the date column to expire old data
        .Ttl("event_date + INTERVAL 90 DAY", "DELETE")
        .Setting("index_granularity", "8192")
        .Comment("Web analytics events with full column customization")
    .Build(database);

PrintSection("1. MergeTree with full column customization");
foreach (var table in schema1.Tables)
    PrintSql(renderer.Render(compiler.CompileCreateTable(table, database)));

// ═══════════════════════════════════════════════════════════
// 2. ReplacingMergeTree with version column
// ═══════════════════════════════════════════════════════════

var schema2 = new SchemaBuilder()
    .Table<UserProfile>("user_profiles")
        .ReplacingMergeTree(u => u.Version)
        .OrderBy(u => u.UserId)
        .Column(u => u.Email).Codec("ZSTD(1)").Table
        .Column(u => u.Plan).LowCardinalityString().Default("'free'").Table
        .Comment("User profiles with last-write-wins deduplication")
    .Build(database);

PrintSection("2. ReplacingMergeTree with version column");
foreach (var table in schema2.Tables)
    PrintSql(renderer.Render(compiler.CompileCreateTable(table, database)));

// ═══════════════════════════════════════════════════════════
// 3. SummingMergeTree with sum columns
// ═══════════════════════════════════════════════════════════

var schema3 = new SchemaBuilder()
    .Table<PageViewCounter>("page_view_counters")
        .SummingMergeTree(p => p.ViewCount, p => p.UniqueUsers, p => p.TotalBytes)
        .OrderBy(p => new { p.ViewDate, p.PagePath })
        .Column(p => p.PagePath).LowCardinalityString().Table
        .Comment("Auto-summed page view counters per day")
    .Build(database);

PrintSection("3. SummingMergeTree with sum columns");
foreach (var table in schema3.Tables)
    PrintSql(renderer.Render(compiler.CompileCreateTable(table, database)));

// ═══════════════════════════════════════════════════════════
// 4. AggregatingMergeTree for pre-aggregated data
// ═══════════════════════════════════════════════════════════

var schema4 = new SchemaBuilder()
    .Table<UserMetricsAgg>("user_metrics_agg")
        .AggregatingMergeTree()
        .OrderBy(m => new { m.MetricDate, m.Source })
        .Column(m => m.Source).LowCardinalityString().Table
        .Column(m => m.UniqueUsers).AggregateFunction("uniq", new ChUInt64()).Table
        .Column(m => m.TotalRevenue).AggregateFunction("sum", new ChDecimal(18, 4)).Table
        .Column(m => m.AvgSessionDuration).AggregateFunction("avg", new ChFloat64()).Table
        .Comment("Pre-aggregated user metrics for fast dashboards")
    .Build(database);

PrintSection("4. AggregatingMergeTree for pre-aggregated data");
foreach (var table in schema4.Tables)
    PrintSql(renderer.Render(compiler.CompileCreateTable(table, database)));

// ═══════════════════════════════════════════════════════════
// 5. Materialized view with AggregatingMergeTree engine
// ═══════════════════════════════════════════════════════════

var schema5 = new SchemaBuilder()
    .Table<WebEvent>("web_events")
        .MergeTree()
        .OrderBy(e => new { e.EventDate, e.Url })
    .MaterializedView("mv_daily_revenue")
        .AggregatingMergeTree()
        .OrderBy("event_date", "country")
        .SelectQuery(
            "SELECT " +
            "toDate(timestamp) AS event_date, " +
            "country, " +
            "uniqState(event_id) AS unique_events, " +
            "sumState(revenue) AS total_revenue " +
            "FROM analytics.web_events " +
            "GROUP BY event_date, country")
        .Comment("Daily revenue aggregation by country")
    .Build(database);

PrintSection("5. Materialized view with AggregatingMergeTree");
foreach (var mv in schema5.MaterializedViews)
    PrintSql(renderer.Render(compiler.CompileCreateMaterializedView(mv, database)));

// ═══════════════════════════════════════════════════════════
// 6. Dictionary with SourceClickHouse, Cache layout, Lifetime
// ═══════════════════════════════════════════════════════════

var schema6 = new SchemaBuilder()
    .Dictionary("country_names")
        .PrimaryKey("country_code")
        .Attribute("country_name", "String")
        .Attribute("continent", "String", defaultExpression: "'Unknown'")
        .Attribute("population", "UInt64", defaultExpression: "0")
        .SourceClickHouse(db: database, table: "countries_source", host: "localhost", port: "9000")
        .Cache(sizeInCells: 50000)
        .Lifetime(min: 60, max: 300)
        .Comment("Country name lookup dictionary with cache layout")
    .Build(database);

PrintSection("6. Dictionary with Cache layout and ClickHouse source");
foreach (var dict in schema6.Dictionaries)
    PrintSql(renderer.Render(compiler.CompileCreateDictionary(dict, database)));

// ═══════════════════════════════════════════════════════════
// 7. Projections and skipping indexes
//    bloom_filter index, minmax index, projection
// ═══════════════════════════════════════════════════════════

var schema7 = new SchemaBuilder()
    .Table<WebEvent>("web_events_indexed")
        .MergeTree()
        .OrderBy(e => new { e.EventDate, e.Url })
        .PartitionByMonth(e => e.EventDate)
        // bloom_filter index for fast string lookups
        .Index("idx_country_bf", "country", "bloom_filter(0.01)", 4)
        // minmax index for range queries on response_time
        .Index("idx_response_time_mm", "response_time", "minmax", 8)
        // Projection: pre-sorted by status_code for fast filtering
        .Projection("proj_by_status", "SELECT * ORDER BY status_code, event_date")
        // Projection: aggregated daily stats
        .Projection("proj_daily_stats",
            "SELECT event_date, count() AS cnt, avg(response_time) AS avg_rt " +
            "GROUP BY event_date")
        .Comment("Web events with skipping indexes and projections")
    .Build(database);

PrintSection("7. Projections and skipping indexes");
foreach (var table in schema7.Tables)
    PrintSql(renderer.Render(compiler.CompileCreateTable(table, database)));

// ═══════════════════════════════════════════════════════════
// 8. Table with partitioning and sampling
//    PartitionByMonth + SampleBy
// ═══════════════════════════════════════════════════════════

var schema8 = new SchemaBuilder()
    .Table<ClickStream>("click_stream")
        .MergeTree()
        .OrderBy(c => new { c.UserHash, c.ClickTime })
        .PartitionByMonth(c => c.ClickTime)
        .SampleBy(c => c.UserHash)
        .Column(c => c.ElementId).LowCardinalityString().Table
        .Column(c => c.PageUrl).Codec("ZSTD(1)").Table
        .Setting("index_granularity", "8192")
        .Comment("Click stream data with monthly partitioning and sampling")
    .Build(database);

PrintSection("8. Table with partitioning and sampling");
foreach (var table in schema8.Tables)
    PrintSql(renderer.Render(compiler.CompileCreateTable(table, database)));

// ═══════════════════════════════════════════════════════════
// Helper methods
// ═══════════════════════════════════════════════════════════

static void PrintSection(string title)
{
    Console.WriteLine();
    Console.WriteLine(new string('=', 60));
    Console.WriteLine(title);
    Console.WriteLine(new string('=', 60));
}

static void PrintSql(string sql)
{
    Console.WriteLine();
    Console.WriteLine(sql);
    Console.WriteLine(";");
}
