namespace Scheduler.Api.Common;

/// <summary>
/// Error codes returned in the "code" field of ProblemDetails, and the HTTP status and title for each.
/// </summary>
public static class ApiErrors
{
    public const string InvalidRequest = "INVALID_REQUEST";
    public const string VehicleNotFound = "VEHICLE_NOT_FOUND";
    public const string ServiceTypeNotFound = "SERVICE_TYPE_NOT_FOUND";
    public const string DealershipNotFound = "DEALERSHIP_NOT_FOUND";
    public const string AppointmentNotFound = "APPOINTMENT_NOT_FOUND";
    public const string InvalidStartTime = "INVALID_START_TIME";
    public const string OutsideBookingWindow = "OUTSIDE_BOOKING_WINDOW";
    public const string OutsideBusinessHours = "OUTSIDE_BUSINESS_HOURS";
    public const string ServiceNotOffered = "SERVICE_NOT_OFFERED";
    public const string VehicleAlreadyBooked = "VEHICLE_ALREADY_BOOKED";
    public const string NoAvailability = "NO_AVAILABILITY";

    private const string CodeField = "code";
    private const string CorrelationIdField = "correlationId";

    public static IResult Create(string code)
    {
        (int statusCode, string title) = Describe(code);
        var extensions = new Dictionary<string, object?> { [CodeField] = code };

        return Results.Problem(statusCode: statusCode, title: title, extensions: extensions);
    }

    public static IResult Create(string code, string detail)
    {
        (int statusCode, string title) = Describe(code);
        var extensions = new Dictionary<string, object?> { [CodeField] = code };

        return Results.Problem(statusCode: statusCode, title: title, detail: detail, extensions: extensions);
    }

    public static IServiceCollection AddApiErrors(this IServiceCollection services)
    {
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                // 400 responses created by the framework (malformed JSON, missing fields) have no code yet.
                // TryAdd keeps a code that our own code already set.
                if (context.ProblemDetails.Status == StatusCodes.Status400BadRequest)
                {
                    context.ProblemDetails.Extensions.TryAdd(CodeField, InvalidRequest);
                }

                // Every error response carries the same id as the X-Correlation-Id header,
                // so a client can quote one id to find the matching logs.
                string? correlationId = CorrelationIdMiddleware.GetCorrelationId(context.HttpContext);
                if (correlationId is not null)
                {
                    context.ProblemDetails.Extensions[CorrelationIdField] = correlationId;
                }
            };
        });

        return services;
    }

    private static (int StatusCode, string Title) Describe(string code)
    {
        switch (code)
        {
            case InvalidRequest:
                return (StatusCodes.Status400BadRequest, "The request is malformed or missing required fields.");
            case VehicleNotFound:
                return (StatusCodes.Status404NotFound, "The vehicle was not found.");
            case ServiceTypeNotFound:
                return (StatusCodes.Status404NotFound, "The service type was not found.");
            case DealershipNotFound:
                return (StatusCodes.Status404NotFound, "The dealership was not found.");
            case AppointmentNotFound:
                return (StatusCodes.Status404NotFound, "The appointment was not found.");
            case InvalidStartTime:
                return (StatusCodes.Status422UnprocessableEntity, "The start time must be on a 30-minute boundary.");
            case OutsideBookingWindow:
                return (StatusCodes.Status422UnprocessableEntity, "The start time must be at least 30 minutes and at most 30 days ahead.");
            case OutsideBusinessHours:
                return (StatusCodes.Status422UnprocessableEntity, "The appointment must start and end within business hours (08:00-17:00 local time).");
            case ServiceNotOffered:
                return (StatusCodes.Status422UnprocessableEntity, "The dealership has no active technician qualified for this service.");
            case VehicleAlreadyBooked:
                return (StatusCodes.Status409Conflict, "The vehicle already has an appointment overlapping the requested time.");
            case NoAvailability:
                return (StatusCodes.Status409Conflict, "No qualified technician or service bay is available for the requested time.");
            default:
                throw new ArgumentOutOfRangeException(nameof(code), code, "Unknown error code.");
        }
    }
}
