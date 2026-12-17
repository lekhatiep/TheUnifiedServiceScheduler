namespace Scheduler.Api.Data;

/// <summary>A service type that a technician is qualified to perform.</summary>
public class TechnicianServiceType
{
    public int TechnicianId { get; set; }
    public int ServiceTypeId { get; set; }
}
