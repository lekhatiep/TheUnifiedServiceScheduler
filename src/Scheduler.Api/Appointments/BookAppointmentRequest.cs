using System.ComponentModel.DataAnnotations;

namespace Scheduler.Api.Appointments;

/// <summary>
/// Booking request. Ids are nullable so a missing field fails validation with 400
/// instead of defaulting to 0 and turning into a misleading 404.
/// StartTime is a string because System.Text.Json silently assumes the server's time zone
/// when the offset is missing; SchedulingRules.TryParseStartTime rejects that case.
/// </summary>
public record BookAppointmentRequest(
    [Required] int? VehicleId,
    [Required] int? ServiceTypeId,
    [Required] int? DealershipId,
    [Required] string? StartTime);
