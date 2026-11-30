using System.Collections.Concurrent;
using ServiceA.Models;

namespace ServiceA.Services;

public class BookingStore
{
    private readonly ConcurrentDictionary<string, Booking> _bookings = new();

    public IEnumerable<Booking> GetAll() => _bookings.Values;

    public Booking? GetById(string id) =>
        _bookings.TryGetValue(id, out var b) ? b : null;

    public void Add(Booking booking) =>
        _bookings[booking.Id] = booking;

    public bool Update(Booking booking)
    {
        if (!_bookings.ContainsKey(booking.Id)) return false;
        booking.UpdatedAt = DateTime.UtcNow;
        _bookings[booking.Id] = booking;
        return true;
    }

    public bool Delete(string id) =>
        _bookings.TryRemove(id, out _);

    public void Reset()
    {
        _bookings.Clear();
    }

    public IEnumerable<Booking> GetByResourceId(string resourceId) =>
        _bookings.Values.Where(b => b.ResourceId == resourceId && b.Status == BookingStatus.Active);
}
