using Microsoft.AspNetCore.Mvc;
using Scheduler.Api.Common;
using Scheduler.Api.Data;

namespace Scheduler.Api.Appointments;

[ApiController]
[Route("api/appointments")]
public class AppointmentsController : ControllerBase
{
    private const string StartTimeFormatDetail =
        "startTime must be an ISO 8601 date-time with an offset, for example 2026-12-20T09:00:00+07:00.";

    private readonly BookingService _bookingService;

    public AppointmentsController(BookingService bookingService)
    {
        _bookingService = bookingService;
    }

    /// <summary>Books a service appointment. The technician and service bay are chosen by the system.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(AppointmentResponse), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IResult> BookAsync(BookAppointmentRequest request, CancellationToken cancellationToken)
    {
        // [ApiController] already returned 400 for malformed JSON or missing fields, so the ids are not null here
        if (!SchedulingRules.TryParseStartTime(request.StartTime, out DateTimeOffset startTime))
        {
            return ApiErrors.Create(ApiErrors.InvalidRequest, StartTimeFormatDetail);
        }

        BookingResult result = await _bookingService.BookAsync(
            request.VehicleId!.Value,
            request.ServiceTypeId!.Value,
            request.DealershipId!.Value,
            startTime,
            cancellationToken);

        if (result.ErrorCode is not null)
        {
            return ApiErrors.Create(result.ErrorCode);
        }

        Appointment appointment = result.Appointment!;
        return Results.Created($"/api/appointments/{appointment.Id}", AppointmentResponse.From(appointment));
    }

    /// <summary>Returns a booked appointment.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(AppointmentResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IResult> GetAsync(int id, CancellationToken cancellationToken)
    {
        Appointment? appointment = await _bookingService.GetAppointmentAsync(id, cancellationToken);
        if (appointment is null)
        {
            return ApiErrors.Create(ApiErrors.AppointmentNotFound);
        }

        return Results.Ok(AppointmentResponse.From(appointment));
    }
}
