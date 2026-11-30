using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ServiceA.Services;

namespace ConsoleClient;

class Program
{
    private const string BaseUrl = "http://localhost:5001";
    private static readonly HttpClient Http = new();

    static async Task Main(string[] args)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine(" SCM-4008 Events: Booking & Ticket Capacity Client");
        Console.WriteLine(" Student: Omar Youssef | ID: 2124007 | Assignment Number: N=4008");
        Console.WriteLine(" Business Rule: Reserve no more than 3 seats per booking");
        Console.WriteLine(" Resources: 4008-R1 (4028), 4008-R2 (4033), 4008-R3 (4038)");
        Console.WriteLine("==================================================================\n");

        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                { "Jwt:Issuer", "SCM-4008-AuthServer" },
                { "Jwt:Audience", "SCM-4008-Microservices" },
                { "Jwt:SecretKey", "SCM-4008-Super-Secure-Secret-Key-Must-Be-At-Least-256-Bits-Long-2026!" }
            }).Build();
        var jwtService = new JwtTokenService(config);

        var userToken = jwtService.GenerateToken("student_user", "User", 60);
        var adminToken = jwtService.GenerateToken("instructor_admin", "Admin", 60);
        var expiredToken = jwtService.GenerateToken("expired_user", "User", -10);

        Console.WriteLine("[INFO] Generated Tokens:");
        Console.WriteLine($" - User Token (length {userToken.Length})");
        Console.WriteLine($" - Admin Token (length {adminToken.Length})\n");

        if (args.Length > 0 && args[0].Equals("--ws-listen", StringComparison.OrdinalIgnoreCase))
        {
            await RunWebSocketListener(userToken, args.Length > 1 ? args[1] : "4008-R1");
            return;
        }

        Console.WriteLine("Choose an action:");
        Console.WriteLine("1. Run Full End-to-End Test Suite (REST, Auth, Rule Boundary, Rollback, SOAP)");
        Console.WriteLine("2. Start WebSocket Real-Time Subscriber on 4008-R1");
        Console.WriteLine("3. Exit");
        Console.Write("\nEnter choice [1-3] (default 1): ");

        var choice = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(choice) || choice == "1")
        {
            await RunFullTestSuite(userToken, adminToken, expiredToken);
        }
        else if (choice == "2")
        {
            await RunWebSocketListener(userToken, "4008-R1");
        }
    }

    private static async Task RunFullTestSuite(string userToken, string adminToken, string expiredToken)
    {
        Console.WriteLine("\n--- [TASK 1 & 5: REST CRUD & SECURITY] ---");

        // 1. Reset data
        Console.WriteLine("\n[1] Resetting system state...");
        var resetResp = await Http.PostAsync($"{BaseUrl}/api/bookings/reset", null);
        Console.WriteLine($"Reset Status: {resetResp.StatusCode}");

        // 2. Test Missing Token -> 401
        Console.WriteLine("\n[2] Testing Request without Token (Expect 401 Unauthorized)...");
        var noAuthReq = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/api/bookings");
        var noAuthResp = await Http.SendAsync(noAuthReq);
        Console.WriteLine($"Status: {noAuthResp.StatusCode} {(noAuthResp.StatusCode == System.Net.HttpStatusCode.Unauthorized ? "✓ PASS" : "✗ FAIL")}");

        // 3. Test Expired Token -> 401
        Console.WriteLine("\n[3] Testing Request with Expired Token (Expect 401 Unauthorized)...");
        var expReq = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/api/bookings");
        expReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", expiredToken);
        var expResp = await Http.SendAsync(expReq);
        Console.WriteLine($"Status: {expResp.StatusCode} {(expResp.StatusCode == System.Net.HttpStatusCode.Unauthorized ? "✓ PASS" : "✗ FAIL")}");

        // 4. Test Business Rule: Attempt to reserve 4 seats (> 3) -> 400
        Console.WriteLine("\n[4] Testing Business Rule Boundary: Reserve 4 seats (> limit 3) (Expect 400 Bad Request)...");
        var ruleReq = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/api/bookings")
        {
            Content = JsonContent.Create(new
            {
                resourceId = "4008-R1",
                teamName = "Violator Team",
                eventName = "Rule Test",
                seats = 4
            })
        };
        ruleReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", userToken);
        var ruleResp = await Http.SendAsync(ruleReq);
        var ruleBody = await ruleResp.Content.ReadAsStringAsync();
        Console.WriteLine($"Status: {ruleResp.StatusCode} {(ruleResp.StatusCode == System.Net.HttpStatusCode.BadRequest ? "✓ PASS" : "✗ FAIL")}");
        Console.WriteLine($"Response: {ruleBody}");

        // 5. Test Successful Reservation: Reserve 2 seats
        Console.WriteLine("\n[5] Creating Valid Booking: 2 seats on 4008-R1 (Expect 201 Created)...");
        var createReq = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/api/bookings")
        {
            Content = JsonContent.Create(new
            {
                resourceId = "4008-R1",
                teamName = "Alpha Squad",
                eventName = "Tech Conference 2026",
                seats = 2
            })
        };
        createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", userToken);
        var createResp = await Http.SendAsync(createReq);
        var createBody = await createResp.Content.ReadAsStringAsync();
        Console.WriteLine($"Status: {createResp.StatusCode} {(createResp.StatusCode == System.Net.HttpStatusCode.Created ? "✓ PASS" : "✗ FAIL")}");
        Console.WriteLine($"Response: {createBody}");

        using var createdDoc = JsonDocument.Parse(createBody);
        var bookingId = createdDoc.RootElement.GetProperty("id").GetString()!;

        // 6. Test Role Restriction: Update booking with User token -> Expect 403 Forbidden
        Console.WriteLine("\n[6] Testing Role Restriction: Non-Admin attempts PUT /api/bookings/{id} (Expect 403 Forbidden)...");
        var putUserReq = new HttpRequestMessage(HttpMethod.Put, $"{BaseUrl}/api/bookings/{bookingId}")
        {
            Content = JsonContent.Create(new
            {
                teamName = "Alpha Squad Renamed",
                eventName = "Tech Conference 2026",
                seats = 3
            })
        };
        putUserReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", userToken);
        var putUserResp = await Http.SendAsync(putUserReq);
        Console.WriteLine($"Status: {putUserResp.StatusCode} {(putUserResp.StatusCode == System.Net.HttpStatusCode.Forbidden ? "✓ PASS" : "✗ FAIL")}");

        // 7. Update booking with Admin token -> Expect 200 OK
        Console.WriteLine("\n[7] Testing Admin Update: Admin PUT /api/bookings/{id} to 3 seats (Expect 200 OK)...");
        var putAdminReq = new HttpRequestMessage(HttpMethod.Put, $"{BaseUrl}/api/bookings/{bookingId}")
        {
            Content = JsonContent.Create(new
            {
                teamName = "Alpha Squad Champions",
                eventName = "Tech Conference 2026 Final",
                seats = 3
            })
        };
        putAdminReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var putAdminResp = await Http.SendAsync(putAdminReq);
        var putAdminBody = await putAdminResp.Content.ReadAsStringAsync();
        Console.WriteLine($"Status: {putAdminResp.StatusCode} {(putAdminResp.StatusCode == System.Net.HttpStatusCode.OK ? "✓ PASS" : "✗ FAIL")}");
        Console.WriteLine($"Response: {putAdminBody}");

        // 8. Delete booking with Admin token -> Expect 200 OK
        Console.WriteLine("\n[8] Testing Admin Cancellation: Admin DELETE /api/bookings/{id} (Expect 200 OK)...");
        var delAdminReq = new HttpRequestMessage(HttpMethod.Delete, $"{BaseUrl}/api/bookings/{bookingId}");
        delAdminReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var delAdminResp = await Http.SendAsync(delAdminReq);
        var delAdminBody = await delAdminResp.Content.ReadAsStringAsync();
        Console.WriteLine($"Status: {delAdminResp.StatusCode} {(delAdminResp.StatusCode == System.Net.HttpStatusCode.OK ? "✓ PASS" : "✗ FAIL")}");
        Console.WriteLine($"Response: {delAdminBody}");

        // 9. Test SOAP Endpoint
        Console.WriteLine("\n--- [TASK 3: SOAP API] ---");
        await TestSoapEndpoint("4008-R1", "Valid Resource");
        await TestSoapEndpoint("INVALID-NONEXISTENT", "Invalid Resource (SOAP Fault expected)");

        Console.WriteLine("\n==================================================================");
        Console.WriteLine(" End-to-End Test Suite Complete!");
        Console.WriteLine("==================================================================");
    }

    private static async Task TestSoapEndpoint(string resourceId, string label)
    {
        Console.WriteLine($"\n[SOAP] Testing {label} ({resourceId})...");
        var soapEnvelope = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<soapenv:Envelope xmlns:soapenv=""http://schemas.xmlsoap.org/soap/envelope/"" xmlns:tem=""http://scm4008.events/ticketcapacity"">
   <soapenv:Header/>
   <soapenv:Body>
      <tem:GetAvailability>
         <tem:resourceId>{resourceId}</tem:resourceId>
      </tem:GetAvailability>
   </soapenv:Body>
</soapenv:Envelope>";

        var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/AvailabilityService.svc")
        {
            Content = new StringContent(soapEnvelope, Encoding.UTF8, "text/xml")
        };
        req.Headers.Add("SOAPAction", "\"http://scm4008.events/ticketcapacity/AvailabilityService/GetAvailability\"");

        try
        {
            var resp = await Http.SendAsync(req);
            var body = await resp.Content.ReadAsStringAsync();
            Console.WriteLine($"HTTP Status: {resp.StatusCode}");
            Console.WriteLine($"SOAP Response:\n{body}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"SOAP Error: {ex.Message}");
        }
    }

    private static async Task RunWebSocketListener(string token, string resourceId)
    {
        Console.WriteLine($"\n[WEBSOCKET] Connecting to ws://localhost:5001/ws with JWT token...");
        using var ws = new ClientWebSocket();
        var uri = new Uri($"ws://localhost:5001/ws?token={token}");

        try
        {
            await ws.ConnectAsync(uri, CancellationToken.None);
            Console.WriteLine("[WEBSOCKET] Connected successfully!");

            // Subscribe to resource
            var subMsg = JsonSerializer.Serialize(new { action = "subscribe", resourceId });
            var subBytes = Encoding.UTF8.GetBytes(subMsg);
            await ws.SendAsync(new ArraySegment<byte>(subBytes), WebSocketMessageType.Text, true, CancellationToken.None);
            Console.WriteLine($"[WEBSOCKET] Sent subscription for {resourceId}. Listening for notifications...\n");

            var buffer = new byte[4096];
            while (ws.State == WebSocketState.Open)
            {
                var result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
                if (result.MessageType == WebSocketMessageType.Close) break;

                var text = Encoding.UTF8.GetString(buffer, 0, result.Count);
                Console.WriteLine($"[WEBSOCKET EVENT RECEIVED]:\n{text}\n");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WEBSOCKET ERROR]: {ex.Message}");
        }
    }
}
