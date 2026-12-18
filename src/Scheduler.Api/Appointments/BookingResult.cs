using Scheduler.Api.Data;

namespace Scheduler.Api.Appointments;

/// <summary>Outcome of a booking: the saved appointment, or the error code of the first rule that failed.</summary>
public record BookingResult(Appointment? Appointment, string? ErrorCode)
{
    public static BookingResult Success(Appointment appointment)
    {
        return new BookingResult(appointment, null);
    }

    public static BookingResult Failure(string errorCode)
    {
        return new BookingResult(null, errorCode);
    }
}
