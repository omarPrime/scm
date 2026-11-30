using ServiceB.Services;

var builder = WebApplication.CreateBuilder(args);

// Configure Kestrel to listen on port 5002 with HTTP/2 (h2c - cleartext)
builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(5002, listenOptions =>
    {
        listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http2;
    });
});

// Add gRPC services
builder.Services.AddGrpc();

var app = builder.Build();

// Map the TicketCapacity gRPC service
app.MapGrpcService<TicketCapacityService>();

app.MapGet("/", () =>
    "ServiceB: Ticket Capacity gRPC service. Use a gRPC client to communicate.");

app.Run();
