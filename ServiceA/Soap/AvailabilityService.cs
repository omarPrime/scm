using CoreWCF;
using ServiceA.Services;

namespace ServiceA.Soap;

public class AvailabilityService : IAvailabilityService
{
    private readonly GrpcCapacityClient _grpcClient;
    private readonly ILogger<AvailabilityService> _logger;

    public AvailabilityService(GrpcCapacityClient grpcClient, ILogger<AvailabilityService> logger)
    {
        _grpcClient = grpcClient;
        _logger = logger;
    }

    public async Task<AvailabilityDto> GetAvailability(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            var fault = new ResourceFault
            {
                ErrorCode = "INVALID_ARGUMENT",
                Description = "Resource ID cannot be null or empty.",
                RequestedResourceId = resourceId ?? string.Empty
            };
            throw new FaultException<ResourceFault>(fault, new FaultReason("Resource ID is invalid."));
        }

        try
        {
            var reply = await _grpcClient.GetAvailabilityAsync(resourceId);
            if (!reply.Success)
            {
                var fault = new ResourceFault
                {
                    ErrorCode = "RESOURCE_NOT_FOUND",
                    Description = reply.Message,
                    RequestedResourceId = resourceId
                };
                throw new FaultException<ResourceFault>(fault, new FaultReason(reply.Message));
            }

            return new AvailabilityDto
            {
                Success = reply.Success,
                Message = reply.Message,
                ResourceId = reply.ResourceId,
                TotalCapacity = reply.TotalCapacity,
                AvailableCapacity = reply.AvailableCapacity,
                ReservedCapacity = reply.ReservedCapacity
            };
        }
        catch (FaultException<ResourceFault>)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing SOAP GetAvailability for {ResourceId}", resourceId);
            var fault = new ResourceFault
            {
                ErrorCode = "INTERNAL_ERROR",
                Description = $"Downstream error: {ex.Message}",
                RequestedResourceId = resourceId
            };
            throw new FaultException<ResourceFault>(fault, new FaultReason("Failed to retrieve resource availability."));
        }
    }
}
