namespace AspNetCoreApp;

/// <summary>Represents an analytics event stored in ClickHouse.</summary>
public class AnalyticsEvent
{
    public DateTime Timestamp { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string EventName { get; set; } = string.Empty;
    public string Properties { get; set; } = string.Empty;
}

/// <summary>DTO for creating a new event via POST /api/events.</summary>
public class CreateEventRequest
{
    public string UserId { get; set; } = string.Empty;
    public string EventName { get; set; } = string.Empty;
    public string Properties { get; set; } = string.Empty;
}
