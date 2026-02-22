using AspNetCoreApp;
using ClickHouseSharp.Data;
using ClickHouseSharp.DependencyInjection;
using ClickHouseSharp.Query;

var builder = WebApplication.CreateBuilder(args);

// Read ClickHouse settings from configuration.
var connectionString = builder.Configuration["ClickHouse:ConnectionString"]
    ?? "Host=localhost;Port=8123;Username=default;Password=";
var database = builder.Configuration["ClickHouse:Database"] ?? "analytics";

// Register MigrationEngine for schema diffing and migration execution.
builder.Services.AddClickHouseSharp(connectionString, database);

// Register ClickHouseContext as a scoped service for data access.
builder.Services.AddClickHouseContext(connectionString, database);

// Automatically apply pending migrations when the application starts.
builder.Services.AddClickHouseSharpMigrateOnStartup();

var app = builder.Build();

var api = app.MapGroup("/api");

// GET /api/health - Simple health check.
api.MapGet("/health", () => Results.Ok(new { Status = "healthy" }));

// GET /api/events - Returns all analytics events using ClickHouseSet.
api.MapGet("/events", async (ClickHouseContext context, CancellationToken ct) =>
{
    var events = await context.Set<AnalyticsEvent>().ToListAsync(ct);
    return Results.Ok(events);
});

// GET /api/events/{userId} - Returns events filtered by user ID.
// Demonstrates LINQ-style query building with ToSql() + QueryAsync.
api.MapGet("/events/{userId}", async (string userId, ClickHouseContext context, CancellationToken ct) =>
{
    var sql = context.Set<AnalyticsEvent>()
        .AsQueryable()
        .Where(e => e.UserId == userId)
        .ToSql();

    var events = await context.QueryAsync<AnalyticsEvent>(sql, ct);
    return Results.Ok(events);
});

// POST /api/events - Bulk-inserts one or more analytics events.
api.MapPost("/events", async (CreateEventRequest[] requests, ClickHouseContext context, CancellationToken ct) =>
{
    var events = requests.Select(r => new AnalyticsEvent
    {
        Timestamp = DateTime.UtcNow,
        UserId = r.UserId,
        EventName = r.EventName,
        Properties = r.Properties
    });

    await context.BulkInsertAsync(events, ct);
    return Results.Created("/api/events", new { Inserted = requests.Length });
});

app.Run();
