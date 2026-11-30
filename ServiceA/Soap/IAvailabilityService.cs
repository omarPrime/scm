using System.Runtime.Serialization;
using CoreWCF;

namespace ServiceA.Soap;

[DataContract(Namespace = "http://scm4008.events/ticketcapacity")]
public class AvailabilityDto
{
    [DataMember]
    public bool Success { get; set; }

    [DataMember]
    public string Message { get; set; } = string.Empty;

    [DataMember]
    public string ResourceId { get; set; } = string.Empty;

    [DataMember]
    public int TotalCapacity { get; set; }

    [DataMember]
    public int AvailableCapacity { get; set; }

    [DataMember]
    public int ReservedCapacity { get; set; }
}

[DataContract(Namespace = "http://scm4008.events/ticketcapacity")]
public class ResourceFault
{
    [DataMember]
    public string ErrorCode { get; set; } = "RESOURCE_NOT_FOUND";

    [DataMember]
    public string Description { get; set; } = string.Empty;

    [DataMember]
    public string RequestedResourceId { get; set; } = string.Empty;
}

[ServiceContract(Name = "AvailabilityService", Namespace = "http://scm4008.events/ticketcapacity")]
public interface IAvailabilityService
{
    [OperationContract]
    [FaultContract(typeof(ResourceFault))]
    Task<AvailabilityDto> GetAvailability(string resourceId);
}
