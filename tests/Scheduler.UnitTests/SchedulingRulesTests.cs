using Scheduler.Api.Appointments;
using Scheduler.Api.Common;

namespace Scheduler.UnitTests;

public class SchedulingRulesTests
{
    // 2026-12-18 08:00 local time (UTC+7)
    private static readonly DateTimeOffset Now = Local("2026-12-18T08:00");

    // ---------- TryParseStartTime ----------

    [Theory]
    [InlineData("2026-12-20T09:00:00+07:00")]
    [InlineData("2026-12-20T09:00+07:00")]
    [InlineData("2026-12-20T02:00:00Z")]
    [InlineData("2026-12-20T02:00:00.000Z")]
    public void TryParseStartTime_WhenOffsetIsPresent_ReturnsSameInstantInUtc(string value)
    {
        bool isParsed = SchedulingRules.TryParseStartTime(value, out DateTimeOffset startTime);

        Assert.True(isParsed);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 2, 0, 0, TimeSpan.Zero), startTime);
        Assert.Equal(TimeSpan.Zero, startTime.Offset);
    }

    [Fact]
    public void TryParseStartTime_WhenOffsetIsNotLocalOffset_UsesOffsetFromRequest()
    {
        bool isParsed = SchedulingRules.TryParseStartTime("2026-12-20T09:00:00+09:00", out DateTimeOffset startTime);

        Assert.True(isParsed);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero), startTime);
        Assert.Equal(TimeSpan.Zero, startTime.Offset);
    }

    [Theory]
    [InlineData("2026-12-20T09:00:00")]
    [InlineData("2026-12-20T09:00")]
    [InlineData("2026-12-20 09:00:00+07:00")]
    [InlineData("20/12/2026 09:00 +07:00")]
    [InlineData("2026-13-01T09:00:00+07:00")]
    [InlineData("not a date")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void TryParseStartTime_WhenOffsetIsMissingOrFormatIsWrong_ReturnsFalse(string? value)
    {
        bool isParsed = SchedulingRules.TryParseStartTime(value, out _);

        Assert.False(isParsed);
    }

    // ---------- CheckTimeRules: valid cases and boundaries ----------

    [Theory]
    [InlineData("2026-12-20T09:00", 60)]
    [InlineData("2026-12-20T08:00", 30)]  // opens at 08:00
    [InlineData("2026-12-20T16:00", 60)]  // ends exactly at 17:00
    [InlineData("2026-12-20T15:00", 120)] // 2-hour service starts at 15:00 at the latest
    [InlineData("2026-12-18T08:30", 30)]  // exactly 30 minutes ahead
    [InlineData("2027-01-17T08:00", 60)]  // exactly 30 days ahead
    public void CheckTimeRules_WhenAllRulesPass_ReturnsNull(string localStart, int durationMinutes)
    {
        string? errorCode = SchedulingRules.CheckTimeRules(Slot(localStart, durationMinutes), Now);

        Assert.Null(errorCode);
    }

    [Theory]
    [InlineData("2026-12-20T09:15")]
    [InlineData("2026-12-20T09:01")]
    [InlineData("2026-12-20T09:00:30")]
    public void CheckTimeRules_WhenStartIsNotOnSlotBoundary_ReturnsInvalidStartTime(string localStart)
    {
        string? errorCode = SchedulingRules.CheckTimeRules(Slot(localStart, 60), Now);

        Assert.Equal(ApiErrors.InvalidStartTime, errorCode);
    }

    [Theory]
    [InlineData("2026-12-18T08:00")]  // now
    [InlineData("2026-12-17T09:00")]  // in the past
    [InlineData("2027-01-17T08:30")]  // 30 days and 30 minutes ahead
    public void CheckTimeRules_WhenStartIsOutsideBookingWindow_ReturnsOutsideBookingWindow(string localStart)
    {
        string? errorCode = SchedulingRules.CheckTimeRules(Slot(localStart, 30), Now);

        Assert.Equal(ApiErrors.OutsideBookingWindow, errorCode);
    }

    [Fact]
    public void CheckTimeRules_WhenStartIsLessThan30MinutesAhead_ReturnsOutsideBookingWindow()
    {
        DateTimeOffset now = Local("2026-12-18T08:01");

        string? errorCode = SchedulingRules.CheckTimeRules(Slot("2026-12-18T08:30", 30), now);

        Assert.Equal(ApiErrors.OutsideBookingWindow, errorCode);
    }

    [Theory]
    [InlineData("2026-12-20T07:30", 30)]  // starts before 08:00
    [InlineData("2026-12-20T16:30", 60)]  // ends at 17:30
    [InlineData("2026-12-20T15:30", 120)] // 2-hour service ends at 17:30
    [InlineData("2026-12-20T17:00", 30)]  // starts at closing time
    [InlineData("2026-12-20T23:30", 60)]  // crosses midnight
    public void CheckTimeRules_WhenOutsideBusinessHours_ReturnsOutsideBusinessHours(string localStart, int durationMinutes)
    {
        string? errorCode = SchedulingRules.CheckTimeRules(Slot(localStart, durationMinutes), Now);

        Assert.Equal(ApiErrors.OutsideBusinessHours, errorCode);
    }

    // ---------- CheckTimeRules: order of rules ----------

    [Fact]
    public void CheckTimeRules_WhenSlotAndWindowAreBothWrong_ReturnsInvalidStartTimeFirst()
    {
        string? errorCode = SchedulingRules.CheckTimeRules(Slot("2027-02-01T09:15", 60), Now);

        Assert.Equal(ApiErrors.InvalidStartTime, errorCode);
    }

    [Fact]
    public void CheckTimeRules_WhenWindowAndBusinessHoursAreBothWrong_ReturnsOutsideBookingWindowFirst()
    {
        string? errorCode = SchedulingRules.CheckTimeRules(Slot("2026-12-17T20:00", 60), Now);

        Assert.Equal(ApiErrors.OutsideBookingWindow, errorCode);
    }

    // ---------- TimeSlot.Overlaps ----------

    [Theory]
    [InlineData("2026-12-20T10:00", 60, false)] // starts when the booking ends
    [InlineData("2026-12-20T08:00", 60, false)] // ends when the booking starts
    [InlineData("2026-12-20T09:30", 60, true)]  // partial overlap
    [InlineData("2026-12-20T09:00", 60, true)]  // same slot
    [InlineData("2026-12-20T08:00", 180, true)] // contains the booking
    public void Overlaps_ComparedWithBooking0900To1000_ReturnsExpected(string localStart, int durationMinutes, bool expected)
    {
        TimeSlot booking = Slot("2026-12-20T09:00", 60);

        Assert.Equal(expected, booking.Overlaps(Slot(localStart, durationMinutes)));
        Assert.Equal(expected, Slot(localStart, durationMinutes).Overlaps(booking));
    }

    // ---------- ChooseTechnician ----------

    [Fact]
    public void ChooseTechnician_WhenSeveralAreFree_ReturnsTheOneWithFewestBookings()
    {
        // All free at 09:00, with 2, 1 and 2 bookings that day
        TimeSlot requested = Slot("2026-12-20T09:00", 60);
        var technicians = new List<ResourceSchedule>
        {
            Resource(1, Slot("2026-12-20T13:00", 60), Slot("2026-12-20T14:00", 60)),
            Resource(2, Slot("2026-12-20T13:00", 60)),
            Resource(3, Slot("2026-12-20T13:00", 60), Slot("2026-12-20T15:00", 60)),
        };

        int? chosenId = SchedulingRules.ChooseTechnician(technicians, requested);

        Assert.Equal(2, chosenId);
    }

    [Fact]
    public void ChooseTechnician_WhenBookingCountsAreEqual_ReturnsSmallerId()
    {
        // One booking each, listed out of id order so the list order cannot decide
        TimeSlot requested = Slot("2026-12-20T09:00", 60);
        var technicians = new List<ResourceSchedule>
        {
            Resource(5, Slot("2026-12-20T13:00", 60)),
            Resource(3, Slot("2026-12-20T14:00", 60)),
            Resource(4, Slot("2026-12-20T15:00", 60)),
        };

        int? chosenId = SchedulingRules.ChooseTechnician(technicians, requested);

        Assert.Equal(3, chosenId);
    }

    [Fact]
    public void ChooseTechnician_WhenLeastLoadedIsBusy_SkipsToNextFreeTechnician()
    {
        // 1 has fewer bookings but is busy from 09:30, inside the requested 09:00-10:00
        TimeSlot requested = Slot("2026-12-20T09:00", 60);
        var technicians = new List<ResourceSchedule>
        {
            Resource(1, Slot("2026-12-20T09:30", 30)),
            Resource(2, Slot("2026-12-20T13:00", 60), Slot("2026-12-20T14:00", 60)),
        };

        int? chosenId = SchedulingRules.ChooseTechnician(technicians, requested);

        Assert.Equal(2, chosenId);
    }

    [Fact]
    public void ChooseTechnician_WhenAllAreBusy_ReturnsNull()
    {
        // 2 is busy 08:30-09:30, which overlaps the start of the request
        TimeSlot requested = Slot("2026-12-20T09:00", 60);
        var technicians = new List<ResourceSchedule>
        {
            Resource(1, Slot("2026-12-20T09:00", 60)),
            Resource(2, Slot("2026-12-20T08:30", 60)),
        };

        int? chosenId = SchedulingRules.ChooseTechnician(technicians, requested);

        Assert.Null(chosenId);
    }

    [Fact]
    public void ChooseTechnician_WhenListIsEmpty_ReturnsNull()
    {
        int? chosenId = SchedulingRules.ChooseTechnician(new List<ResourceSchedule>(), Slot("2026-12-20T09:00", 60));

        Assert.Null(chosenId);
    }

    // ---------- ChooseServiceBay ----------

    [Fact]
    public void ChooseServiceBay_WhenSeveralAreFree_ReturnsSmallestFreeId()
    {
        // Bay 1 is busy at 09:00. Bays 2 and 3 are free, and bay 2 wins even with more bookings that day.
        TimeSlot requested = Slot("2026-12-20T09:00", 60);
        var serviceBays = new List<ResourceSchedule>
        {
            Resource(3),
            Resource(1, Slot("2026-12-20T09:00", 30)),
            Resource(2, Slot("2026-12-20T10:00", 60), Slot("2026-12-20T11:00", 60)),
        };

        int? chosenId = SchedulingRules.ChooseServiceBay(serviceBays, requested);

        Assert.Equal(2, chosenId);
    }

    [Fact]
    public void ChooseServiceBay_WhenAllAreBusy_ReturnsNull()
    {
        TimeSlot requested = Slot("2026-12-20T09:00", 60);
        var serviceBays = new List<ResourceSchedule>
        {
            Resource(1, Slot("2026-12-20T09:00", 60)),
        };

        int? chosenId = SchedulingRules.ChooseServiceBay(serviceBays, requested);

        Assert.Null(chosenId);
    }

    [Fact]
    public void ChooseServiceBay_WhenListIsEmpty_ReturnsNull()
    {
        int? chosenId = SchedulingRules.ChooseServiceBay(new List<ResourceSchedule>(), Slot("2026-12-20T09:00", 60));

        Assert.Null(chosenId);
    }

    // ---------- DealershipClock ----------

    [Fact]
    public void LocalDayStartUtc_WhenUtcDateDiffersFromLocalDate_ReturnsLocalMidnightInUtc()
    {
        // 2026-12-20 00:30 local is still 2026-12-19 in UTC
        DateTimeOffset instant = Local("2026-12-20T00:30");

        DateTimeOffset dayStart = DealershipClock.LocalDayStartUtc(instant);

        Assert.Equal(new DateTimeOffset(2026, 12, 19, 17, 0, 0, TimeSpan.Zero), dayStart);
    }

    // ---------- helpers ----------

    private static DateTimeOffset Local(string localDateTime)
    {
        DateTime value = DateTime.Parse(localDateTime, System.Globalization.CultureInfo.InvariantCulture);
        return new DateTimeOffset(value, DealershipClock.Offset).ToUniversalTime();
    }

    private static TimeSlot Slot(string localStart, int durationMinutes)
    {
        DateTimeOffset start = Local(localStart);
        return new TimeSlot(start, start.AddMinutes(durationMinutes));
    }

    private static ResourceSchedule Resource(int id, params TimeSlot[] bookings)
    {
        return new ResourceSchedule(id, bookings);
    }
}
