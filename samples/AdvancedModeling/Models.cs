namespace AdvancedModeling;

// ──────────────────────────────────────────────
// 1. MergeTree with full column customization
// ──────────────────────────────────────────────

/// <summary>
/// Web analytics events table demonstrating LowCardinality, codecs, TTL,
/// DateTime64, Decimal, and default expressions.
/// </summary>
public class WebEvent
{
    public Guid EventId { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public string Url { get; set; } = "";
    public string UserAgent { get; set; } = "";
    public string Country { get; set; } = "";
    public string Browser { get; set; } = "";
    public int StatusCode { get; set; }
    public double ResponseTime { get; set; }
    public decimal Revenue { get; set; }
    public DateTime EventDate { get; set; }
}

// ──────────────────────────────────────────────
// 2. ReplacingMergeTree with version column
// ──────────────────────────────────────────────

/// <summary>
/// User profile table using ReplacingMergeTree to keep only the latest version.
/// </summary>
public class UserProfile
{
    public long UserId { get; set; }
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Plan { get; set; } = "";
    public ulong Version { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// ──────────────────────────────────────────────
// 3. SummingMergeTree with sum columns
// ──────────────────────────────────────────────

/// <summary>
/// Daily page view counters using SummingMergeTree for automatic aggregation.
/// </summary>
public class PageViewCounter
{
    public DateOnly ViewDate { get; set; }
    public string PagePath { get; set; } = "";
    public long ViewCount { get; set; }
    public long UniqueUsers { get; set; }
    public long TotalBytes { get; set; }
}

// ──────────────────────────────────────────────
// 4. AggregatingMergeTree for pre-aggregated data
// ──────────────────────────────────────────────

/// <summary>
/// Pre-aggregated user metrics using AggregatingMergeTree.
/// Uses byte[] properties as placeholders for AggregateFunction columns.
/// </summary>
public class UserMetricsAgg
{
    public DateOnly MetricDate { get; set; }
    public string Source { get; set; } = "";
    public byte[] UniqueUsers { get; set; } = [];
    public byte[] TotalRevenue { get; set; } = [];
    public byte[] AvgSessionDuration { get; set; } = [];
}

// ──────────────────────────────────────────────
// 5. Table with partitioning and sampling
// ──────────────────────────────────────────────

/// <summary>
/// Click stream data with monthly partitioning and sampling by user hash.
/// </summary>
public class ClickStream
{
    public Guid ClickId { get; set; }
    public long UserHash { get; set; }
    public DateTime ClickTime { get; set; }
    public string ElementId { get; set; } = "";
    public string PageUrl { get; set; } = "";
    public int PositionX { get; set; }
    public int PositionY { get; set; }
}
