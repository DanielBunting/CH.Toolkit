namespace SnapshotMigrations;

/// <summary>
/// Analytics event tracked in ClickHouse. PascalCase properties map to snake_case columns
/// (EventId -> event_id, EventName -> event_name, etc.).
/// </summary>
public class Event
{
    public Guid EventId { get; set; }
    public long UserId { get; set; }
    public string EventName { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public string Country { get; set; } = string.Empty;
    public decimal Revenue { get; set; }
}

/// <summary>
/// User profile stored in a ReplacingMergeTree table.
/// </summary>
public class UserProfile
{
    public long UserId { get; set; }
    public string Email { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
}
