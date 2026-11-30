using Grpc.Net.Client;
using SCM4008.Grpc;

namespace ServiceA.Services;

public class GrpcCapacityClient
{
    private readonly TicketCapacity.TicketCapacityClient _client;
    private readonly ILogger<GrpcCapacityClient> _logger;

    public GrpcCapacityClient(IConfiguration configuration, ILogger<GrpcCapacityClient> logger)
    {
        _logger = logger;
        var serviceBUrl = configuration["ServiceB:Url"] ?? "http://localhost:5002";
        
        // Allow HTTP/2 without TLS (h2c) for local / internal microservice communication
        AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);
        
        var channel = GrpcChannel.ForAddress(serviceBUrl, new GrpcChannelOptions
        {
            HttpHandler = new SocketsHttpHandler
            {
                EnableMultipleHttp2Connections = true
            }
        });
        _client = new TicketCapacity.TicketCapacityClient(channel);
    }

    public async Task<AvailabilityReply> GetAvailabilityAsync(string resourceId)
    {
        try
        {
            return await _client.GetAvailabilityAsync(new GetAvailabilityRequest { ResourceId = resourceId });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to call ServiceB GetAvailability for {ResourceId}", resourceId);
            throw;
        }
    }

    public async Task<OperationReply> ReserveAsync(string bookingId, string resourceId, int seats)
    {
        try
        {
            return await _client.ReserveAsync(new ReserveRequest
            {
                BookingId = bookingId,
                ResourceId = resourceId,
                Seats = seats
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to call ServiceB Reserve for booking {BookingId}", bookingId);
            throw;
        }
    }

    public async Task<OperationReply> AdjustAsync(string bookingId, string resourceId, int oldSeats, int newSeats)
    {
        try
        {
            return await _client.AdjustAsync(new AdjustRequest
            {
                BookingId = bookingId,
                ResourceId = resourceId,
                OldSeats = oldSeats,
                NewSeats = newSeats
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to call ServiceB Adjust for booking {BookingId}", bookingId);
            throw;
        }
    }

    public async Task<OperationReply> ReleaseAsync(string bookingId, string resourceId, int seats)
    {
        try
        {
            return await _client.ReleaseAsync(new ReleaseRequest
            {
                BookingId = bookingId,
                ResourceId = resourceId,
                Seats = seats
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to call ServiceB Release for booking {BookingId}", bookingId);
            throw;
        }
    }

    public async Task<OperationReply> ResetAsync()
    {
        try
        {
            return await _client.ResetAsync(new ResetRequest());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to call ServiceB Reset");
            throw;
        }
    }

    public async Task<ListResourcesReply> ListResourcesAsync()
    {
        try
        {
            return await _client.ListResourcesAsync(new ListResourcesRequest());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to call ServiceB ListResources");
            throw;
        }
    }
}
