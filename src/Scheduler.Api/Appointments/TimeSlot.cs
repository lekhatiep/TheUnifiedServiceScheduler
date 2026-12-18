namespace Scheduler.Api.Appointments;

/// <summary>Half-open time interval [Start, End).</summary>
public record TimeSlot(DateTimeOffset Start, DateTimeOffset End)
{
    // Half-open: 09:00-10:00 and 10:00-11:00 do not overlap
    public bool Overlaps(TimeSlot other)
    {
        return Start < other.End && other.Start < End;
    }
}
