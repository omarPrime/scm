using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace ServiceA.Services;

public record WebSocketSubscription(string ResourceId, WebSocket Socket, string UserId);

public class BookingWebSocketManager
{
    private readonly ConcurrentDictionary<string, WebSocketSubscription> _subscriptions = new();

    public void Add(string connectionId, WebSocketSubscription sub) =>
        _subscriptions[connectionId] = sub;

    public void Remove(string connectionId) =>
        _subscriptions.TryRemove(connectionId, out _);

    public async Task NotifyAsync(string resourceId, object eventPayload)
    {
        var json = JsonSerializer.Serialize(eventPayload);
        var bytes = Encoding.UTF8.GetBytes(json);
        var segment = new ArraySegment<byte>(bytes);

        var dead = new List<string>();
        foreach (var (id, sub) in _subscriptions)
        {
            if (sub.ResourceId != resourceId) continue;
            if (sub.Socket.State != WebSocketState.Open)
            {
                dead.Add(id);
                continue;
            }
            try
            {
                await sub.Socket.SendAsync(segment, WebSocketMessageType.Text, true, CancellationToken.None);
            }
            catch
            {
                dead.Add(id);
            }
        }
        foreach (var id in dead) Remove(id);
    }
}
