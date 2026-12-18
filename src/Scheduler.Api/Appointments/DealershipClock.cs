namespace Scheduler.Api.Appointments;

/// <summary>
/// The only place that knows the dealerships' local time.
/// All dealerships use Vietnam time (UTC+7, no daylight saving time), so a fixed offset is enough.
/// When a dealership in another time zone is added, store an IANA time zone id per dealership and change only this class.
/// </summary>
public static class DealershipClock
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(7);

    public static DateTimeOffset ToLocal(DateTimeOffset instant)
    {
        return instant.ToOffset(Offset);
    }

    /// <summary>Local midnight of the day that contains the given instant, returned in UTC.</summary>
    public static DateTimeOffset LocalDayStartUtc(DateTimeOffset instant)
    {
        DateTimeOffset local = ToLocal(instant);
        var localMidnight = new DateTimeOffset(local.Date, Offset);
        return localMidnight.ToUniversalTime();
    }

    /// <summary>The given local time of day on the local day that contains the instant.</summary>
    public static DateTimeOffset AtLocalTimeOfDay(DateTimeOffset instant, TimeSpan timeOfDay)
    {
        DateTimeOffset local = ToLocal(instant);
        return new DateTimeOffset(local.Date + timeOfDay, Offset);
    }
}
