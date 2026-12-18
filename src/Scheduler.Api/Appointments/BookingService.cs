using Microsoft.EntityFrameworkCore;
using Scheduler.Api.Common;
using Scheduler.Api.Data;

namespace Scheduler.Api.Appointments;

/// <summary>
/// The I/O side of booking: loads data, takes the locks, asks SchedulingRules to decide, saves the appointment.
/// Checks run in a fixed order (404, then 422, then 409) so a request with several problems always gets the same error.
/// </summary>
public class BookingService
{
    // First key of the two-key advisory lock, so dealership and vehicle locks never collide
    private const int DealershipLockNamespace = 1;
    private const int VehicleLockNamespace = 2;

    private readonly SchedulerDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BookingService> _logger;

    public BookingService(SchedulerDbContext dbContext, TimeProvider timeProvider, ILogger<BookingService> logger)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<BookingResult> BookAsync(
        int vehicleId, int serviceTypeId, int dealershipId, DateTimeOffset startTime, CancellationToken cancellationToken)
    {
        // 404: referenced data must exist, in the order vehicle, service type, dealership
        Vehicle? vehicle = await _dbContext.Vehicles.AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == vehicleId, cancellationToken);
        if (vehicle is null)
        {
            return Reject(ApiErrors.VehicleNotFound, dealershipId, vehicleId);
        }

        ServiceType? serviceType = await _dbContext.ServiceTypes.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == serviceTypeId, cancellationToken);
        if (serviceType is null)
        {
            return Reject(ApiErrors.ServiceTypeNotFound, dealershipId, vehicleId);
        }

        bool dealershipExists = await _dbContext.Dealerships.AnyAsync(d => d.Id == dealershipId, cancellationToken);
        if (!dealershipExists)
        {
            return Reject(ApiErrors.DealershipNotFound, dealershipId, vehicleId);
        }

        // 422: booking rules
        DateTimeOffset startUtc = startTime.ToUniversalTime();
        var requested = new TimeSlot(startUtc, startUtc.AddMinutes(serviceType.DurationMinutes));
        DateTimeOffset now = _timeProvider.GetUtcNow();

        string? timeRuleError = SchedulingRules.CheckTimeRules(requested, now);
        if (timeRuleError is not null)
        {
            return Reject(timeRuleError, dealershipId, vehicleId);
        }

        List<int> qualifiedTechnicianIds = await LoadQualifiedTechnicianIdsAsync(dealershipId, serviceTypeId, cancellationToken);
        if (qualifiedTechnicianIds.Count == 0)
        {
            return Reject(ApiErrors.ServiceNotOffered, dealershipId, vehicleId);
        }

        // 409: availability, decided under locks so concurrent requests see each other's bookings.
        // Locks are always taken in the order dealership then vehicle, which rules out deadlocks.
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        await _dbContext.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock({DealershipLockNamespace}, {dealershipId})", cancellationToken);
        await _dbContext.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock({VehicleLockNamespace}, {vehicleId})", cancellationToken);

        bool isVehicleBooked = await _dbContext.Appointments.AnyAsync(
            a => a.VehicleId == vehicleId
                && a.Status == Appointment.StatusConfirmed
                && a.StartTime < requested.End
                && requested.Start < a.EndTime,
            cancellationToken);
        if (isVehicleBooked)
        {
            return Reject(ApiErrors.VehicleAlreadyBooked, dealershipId, vehicleId);
        }

        List<Appointment> dayAppointments = await LoadDayAppointmentsAsync(dealershipId, requested.Start, cancellationToken);

        List<ResourceSchedule> technicians = BuildTechnicianSchedules(qualifiedTechnicianIds, dayAppointments);
        int? technicianId = SchedulingRules.ChooseTechnician(technicians, requested);
        if (technicianId is null)
        {
            return Reject(ApiErrors.NoAvailability, dealershipId, vehicleId);
        }

        List<int> serviceBayIds = await _dbContext.ServiceBays.AsNoTracking()
            .Where(b => b.DealershipId == dealershipId)
            .Select(b => b.Id)
            .ToListAsync(cancellationToken);
        List<ResourceSchedule> serviceBays = BuildServiceBaySchedules(serviceBayIds, dayAppointments);
        int? serviceBayId = SchedulingRules.ChooseServiceBay(serviceBays, requested);
        if (serviceBayId is null)
        {
            return Reject(ApiErrors.NoAvailability, dealershipId, vehicleId);
        }

        var appointment = new Appointment
        {
            CustomerId = vehicle.CustomerId,
            VehicleId = vehicleId,
            ServiceTypeId = serviceTypeId,
            DealershipId = dealershipId,
            TechnicianId = technicianId.Value,
            ServiceBayId = serviceBayId.Value,
            StartTime = requested.Start,
            EndTime = requested.End,
            Status = Appointment.StatusConfirmed,
            CreatedAt = now,
        };
        _dbContext.Appointments.Add(appointment);

        // A violated exclusion constraint (23P01) is not caught here: with the locks above it means a bug,
        // so it goes to the global exception handler and returns 500.
        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        _logger.LogInformation(
            "Appointment {AppointmentId} booked at dealership {DealershipId} with technician {TechnicianId} in service bay {ServiceBayId}",
            appointment.Id, dealershipId, appointment.TechnicianId, appointment.ServiceBayId);

        return BookingResult.Success(appointment);
    }

    public async Task<Appointment?> GetAppointmentAsync(int id, CancellationToken cancellationToken)
    {
        return await _dbContext.Appointments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
    }

    private BookingResult Reject(string code, int dealershipId, int vehicleId)
    {
        _logger.LogInformation(
            "Booking rejected with {Code} for dealership {DealershipId} and vehicle {VehicleId}",
            code, dealershipId, vehicleId);

        return BookingResult.Failure(code);
    }

    private async Task<List<int>> LoadQualifiedTechnicianIdsAsync(
        int dealershipId, int serviceTypeId, CancellationToken cancellationToken)
    {
        IQueryable<int> query =
            from technician in _dbContext.Technicians
            join skill in _dbContext.TechnicianServiceTypes on technician.Id equals skill.TechnicianId
            where technician.DealershipId == dealershipId
                && technician.IsActive
                && skill.ServiceTypeId == serviceTypeId
            select technician.Id;

        return await query.ToListAsync(cancellationToken);
    }

    // Confirmed appointments of the dealership on the local day of the request.
    // Used both to find busy resources and to count each technician's bookings that day.
    private async Task<List<Appointment>> LoadDayAppointmentsAsync(
        int dealershipId, DateTimeOffset requestedStart, CancellationToken cancellationToken)
    {
        DateTimeOffset dayStart = DealershipClock.LocalDayStartUtc(requestedStart);
        DateTimeOffset dayEnd = dayStart.AddDays(1);

        return await _dbContext.Appointments.AsNoTracking()
            .Where(a => a.DealershipId == dealershipId
                && a.Status == Appointment.StatusConfirmed
                && a.StartTime >= dayStart
                && a.StartTime < dayEnd)
            .ToListAsync(cancellationToken);
    }

    private static List<ResourceSchedule> BuildTechnicianSchedules(
        List<int> technicianIds, List<Appointment> dayAppointments)
    {
        var schedules = new List<ResourceSchedule>();
        foreach (int technicianId in technicianIds)
        {
            var bookings = new List<TimeSlot>();
            foreach (Appointment appointment in dayAppointments)
            {
                if (appointment.TechnicianId == technicianId)
                {
                    bookings.Add(new TimeSlot(appointment.StartTime, appointment.EndTime));
                }
            }

            schedules.Add(new ResourceSchedule(technicianId, bookings));
        }

        return schedules;
    }

    private static List<ResourceSchedule> BuildServiceBaySchedules(
        List<int> serviceBayIds, List<Appointment> dayAppointments)
    {
        var schedules = new List<ResourceSchedule>();
        foreach (int serviceBayId in serviceBayIds)
        {
            var bookings = new List<TimeSlot>();
            foreach (Appointment appointment in dayAppointments)
            {
                if (appointment.ServiceBayId == serviceBayId)
                {
                    bookings.Add(new TimeSlot(appointment.StartTime, appointment.EndTime));
                }
            }

            schedules.Add(new ResourceSchedule(serviceBayId, bookings));
        }

        return schedules;
    }
}
