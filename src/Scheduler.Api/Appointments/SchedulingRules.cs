using System.Globalization;
using Scheduler.Api.Common;

namespace Scheduler.Api.Appointments;

/// <summary>
/// Pure booking rules: no database access and no system clock. The current time and the candidates are passed in,
/// so every rule can be unit tested.
/// </summary>
public static class SchedulingRules
{
    public static readonly TimeSpan SlotLength = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan OpeningTime = TimeSpan.FromHours(8);
    public static readonly TimeSpan ClosingTime = TimeSpan.FromHours(17);
    public static readonly TimeSpan MinimumLeadTime = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan MaximumAdvance = TimeSpan.FromDays(30);

    // ISO 8601 date-times. "K" reads "Z" or an offset such as "+07:00", and reads nothing when the offset is missing.
    private static readonly string[] StartTimeFormats =
    {
        "yyyy-MM-dd'T'HH:mmK",
        "yyyy-MM-dd'T'HH:mm:ssK",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK",
    };

    /// <summary>
    /// Parses an ISO 8601 start time that must carry an offset. A value without an offset is rejected
    /// instead of guessing the time zone, which could shift the appointment by hours.
    /// </summary>
    public static bool TryParseStartTime(string? value, out DateTimeOffset startTimeUtc)
    {
        startTimeUtc = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        // RoundtripKind reports DateTimeKind.Unspecified when the text has no offset
        bool isDateTime = DateTime.TryParseExact(
            value, StartTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime parsed);
        if (!isDateTime || parsed.Kind == DateTimeKind.Unspecified)
        {
            return false;
        }

        bool isDateTimeOffset = DateTimeOffset.TryParseExact(
            value, StartTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset withOffset);
        if (!isDateTimeOffset)
        {
            return false;
        }

        startTimeUtc = withOffset.ToUniversalTime();
        return true;
    }

    /// <summary>
    /// Checks the time rules in a fixed order and returns the code of the first rule that fails, or null when all pass.
    /// </summary>
    public static string? CheckTimeRules(TimeSlot requested, DateTimeOffset now)
    {
        if (!IsOnSlotBoundary(requested.Start))
        {
            return ApiErrors.InvalidStartTime;
        }

        bool isTooSoon = requested.Start < now + MinimumLeadTime;
        bool isTooFar = requested.Start > now + MaximumAdvance;
        if (isTooSoon || isTooFar)
        {
            return ApiErrors.OutsideBookingWindow;
        }

        if (!IsWithinBusinessHours(requested))
        {
            return ApiErrors.OutsideBusinessHours;
        }

        return null;
    }

    /// <summary>
    /// Picks the free technician with the fewest bookings that day; ties go to the smaller id.
    /// Returns null when every technician is busy.
    /// </summary>
    public static int? ChooseTechnician(IReadOnlyList<ResourceSchedule> technicians, TimeSlot requested)
    {
        ResourceSchedule? chosen = null;
        foreach (ResourceSchedule technician in technicians)
        {
            if (IsBusy(technician, requested))
            {
                continue;
            }

            if (chosen is null || IsBetterTechnician(technician, chosen))
            {
                chosen = technician;
            }
        }

        return chosen?.Id;
    }

    /// <summary>Picks the free service bay with the smallest id. Returns null when every bay is busy.</summary>
    public static int? ChooseServiceBay(IReadOnlyList<ResourceSchedule> serviceBays, TimeSlot requested)
    {
        int? chosenId = null;
        foreach (ResourceSchedule serviceBay in serviceBays)
        {
            if (IsBusy(serviceBay, requested))
            {
                continue;
            }

            if (chosenId is null || serviceBay.Id < chosenId)
            {
                chosenId = serviceBay.Id;
            }
        }

        return chosenId;
    }

    private static bool IsOnSlotBoundary(DateTimeOffset start)
    {
        TimeSpan localTimeOfDay = DealershipClock.ToLocal(start).TimeOfDay;
        return localTimeOfDay.Ticks % SlotLength.Ticks == 0;
    }

    private static bool IsWithinBusinessHours(TimeSlot requested)
    {
        DateTimeOffset opening = DealershipClock.AtLocalTimeOfDay(requested.Start, OpeningTime);
        DateTimeOffset closing = DealershipClock.AtLocalTimeOfDay(requested.Start, ClosingTime);
        return requested.Start >= opening && requested.End <= closing;
    }

    private static bool IsBusy(ResourceSchedule resource, TimeSlot requested)
    {
        foreach (TimeSlot booking in resource.Bookings)
        {
            if (booking.Overlaps(requested))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsBetterTechnician(ResourceSchedule candidate, ResourceSchedule current)
    {
        if (candidate.Bookings.Count != current.Bookings.Count)
        {
            return candidate.Bookings.Count < current.Bookings.Count;
        }

        return candidate.Id < current.Id;
    }
}
