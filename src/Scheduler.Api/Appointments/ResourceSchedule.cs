namespace Scheduler.Api.Appointments;

/// <summary>A technician or service bay with its confirmed bookings on the requested local day.</summary>
public record ResourceSchedule(int Id, IReadOnlyList<TimeSlot> Bookings);
