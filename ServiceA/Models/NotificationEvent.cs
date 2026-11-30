namespace ServiceA.Models;

public class NotificationEvent
{
    public string TransactionId { get; set; } = string.Empty;
    public string ResourceId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty; // CREATED, UPDATED, CANCELLED
    public int RemainingCapacity { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
