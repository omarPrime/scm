using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using ServiceA.Services;

namespace ServiceA.WebSockets;

public class WebSocketHandler
{
    private static readonly HashSet<string> ValidResources = new(StringComparer.Ordinal)
    {
        "4008-R1",
        "4008-R2",
        "4008-R3"
    };

    public static async Task HandleAsync(
        HttpContext context,
        WebSocket webSocket,
        BookingWebSocketManager manager,
        JwtTokenService jwtService,
        ILogger logger)
    {
        // 1. Authenticate WebSocket Handshake via JWT
        string? token = context.Request.Query["token"].FirstOrDefault();
        if (string.IsNullOrEmpty(token))
        {
            var authHeader = context.Request.Headers.Authorization.FirstOrDefault();
            if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                token = authHeader["Bearer ".Length..].Trim();
            }
        }

        if (string.IsNullOrEmpty(token))
        {
            logger.LogWarning("WebSocket handshake rejected: missing JWT token.");
            await webSocket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "Missing JWT token.", CancellationToken.None);
            return;
        }

        var principal = jwtService.ValidateToken(token);
        if (principal == null)
        {
            logger.LogWarning("WebSocket handshake rejected: invalid or expired JWT token.");
            await webSocket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "Invalid or expired JWT token.", CancellationToken.None);
            return;
        }

        var username = principal.Identity?.Name ?? "authenticated_user";
        var connectionId = Guid.NewGuid().ToString();
        logger.LogInformation("WebSocket connected: ConnectionId={ConnectionId}, User={User}", connectionId, username);

        // Send connection welcome message
        var welcomeMsg = JsonSerializer.Serialize(new
        {
            status = "connected",
            connectionId,
            user = username,
            message = "Send { \"action\": \"subscribe\", \"resourceId\": \"4008-R1\" } to subscribe to resource updates."
        });
        await SendJsonAsync(webSocket, welcomeMsg);

        var buffer = new byte[1024 * 4];
        string? subscribedResource = null;

        try
        {
            while (webSocket.State == WebSocketState.Open)
            {
                var result = await webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }

                var messageText = Encoding.UTF8.GetString(buffer, 0, result.Count);
                try
                {
                    using var doc = JsonDocument.Parse(messageText);
                    var root = doc.RootElement;

                    if (root.TryGetProperty("action", out var actionProp) &&
                        actionProp.GetString()?.Equals("subscribe", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        var resourceId = root.TryGetProperty("resourceId", out var rProp) ? rProp.GetString() : null;

                        if (string.IsNullOrWhiteSpace(resourceId) || !ValidResources.Contains(resourceId))
                        {
                            var errMsg = JsonSerializer.Serialize(new
                            {
                                error = $"Invalid resource ID: '{resourceId}'. Valid resources are 4008-R1, 4008-R2, 4008-R3."
                            });
                            await SendJsonAsync(webSocket, errMsg);
                            continue;
                        }

                        subscribedResource = resourceId;
                        manager.Add(connectionId, new WebSocketSubscription(resourceId, webSocket, username));

                        var ackMsg = JsonSerializer.Serialize(new
                        {
                            status = "subscribed",
                            resourceId,
                            message = $"Subscribed successfully to updates for {resourceId}."
                        });
                        await SendJsonAsync(webSocket, ackMsg);
                        logger.LogInformation("Connection {ConnectionId} subscribed to {ResourceId}", connectionId, resourceId);
                    }
                    else
                    {
                        var unknownMsg = JsonSerializer.Serialize(new
                        {
                            error = "Unknown action. Expected { \"action\": \"subscribe\", \"resourceId\": \"...\" }"
                        });
                        await SendJsonAsync(webSocket, unknownMsg);
                    }
                }
                catch (JsonException ex)
                {
                    var parseErrMsg = JsonSerializer.Serialize(new
                    {
                        error = "Malformed JSON message.",
                        details = ex.Message
                    });
                    await SendJsonAsync(webSocket, parseErrMsg);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "WebSocket error on connection {ConnectionId}", connectionId);
        }
        finally
        {
            manager.Remove(connectionId);
            if (webSocket.State == WebSocketState.Open || webSocket.State == WebSocketState.CloseReceived)
            {
                await webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
            }
            logger.LogInformation("WebSocket disconnected: ConnectionId={ConnectionId}", connectionId);
        }
    }

    private static async Task SendJsonAsync(WebSocket socket, string json)
    {
        if (socket.State == WebSocketState.Open)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
        }
    }
}
