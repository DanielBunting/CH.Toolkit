namespace GettingStarted;

/// <summary>
/// Represents an analytics event tracked in ClickHouse.
/// PascalCase properties automatically map to snake_case columns:
///   EventId -> event_id, UserId -> user_id, EventName -> event_name, etc.
/// </summary>
public class Event
{
    public Guid EventId { get; set; }
    public long UserId { get; set; }
    public string EventName { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public string Properties { get; set; } = string.Empty;
}

/// <summary>
/// Represents a user profile stored in a ReplacingMergeTree table.
/// The ReplacingMergeTree engine deduplicates rows by ORDER BY key,
/// keeping the row with the latest UpdatedAt value.
/// </summary>
public class UserProfile
{
    public long UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
