namespace Scheduler.Api.Data;

public class Appointment
{
    public const string StatusConfirmed = "confirmed";

    public int Id { get; set; }

    // Snapshot of the vehicle owner at booking time
    public int CustomerId { get; set; }
    public int VehicleId { get; set; }
    public int ServiceTypeId { get; set; }
    public int DealershipId { get; set; }
    public int TechnicianId { get; set; }
    public int ServiceBayId { get; set; }

    // Half-open interval [StartTime, EndTime), in UTC
    public DateTimeOffset StartTime { get; set; }
    public DateTimeOffset EndTime { get; set; }

    public required string Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
