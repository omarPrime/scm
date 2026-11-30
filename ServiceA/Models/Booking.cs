using System.Collections.Concurrent;

namespace ServiceA.Models;

public enum BookingStatus { Active, Cancelled }

public class Booking
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string ResourceId { get; set; } = string.Empty;
    public string TeamName { get; set; } = string.Empty;
    public string EventName { get; set; } = string.Empty;
    public int Seats { get; set; }
    public BookingStatus Status { get; set; } = BookingStatus.Active;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class CreateBookingRequest
{
    public string ResourceId { get; set; } = string.Empty;
    public string TeamName { get; set; } = string.Empty;
    public string EventName { get; set; } = string.Empty;
    public int Seats { get; set; }
}

public class UpdateBookingRequest
{
    public string TeamName { get; set; } = string.Empty;
    public string EventName { get; set; } = string.Empty;
    public int Seats { get; set; }
}
