using Scheduler.Api.Data;

namespace Scheduler.Api.Appointments;

/// <summary>Appointment returned by the API. Times are always in UTC.</summary>
public record AppointmentResponse(
    int Id,
    int CustomerId,
    int VehicleId,
    int ServiceTypeId,
    int DealershipId,
    int TechnicianId,
    int ServiceBayId,
    DateTimeOffset StartTime,
    DateTimeOffset EndTime,
    string Status)
{
    public static AppointmentResponse From(Appointment appointment)
    {
        return new AppointmentResponse(
            appointment.Id,
            appointment.CustomerId,
            appointment.VehicleId,
            appointment.ServiceTypeId,
            appointment.DealershipId,
            appointment.TechnicianId,
            appointment.ServiceBayId,
            appointment.StartTime.ToUniversalTime(),
            appointment.EndTime.ToUniversalTime(),
            appointment.Status);
    }
}
