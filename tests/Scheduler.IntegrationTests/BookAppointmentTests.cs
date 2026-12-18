using System.Net;
using System.Net.Http.Json;
using Scheduler.Api.Appointments;
using Scheduler.Api.Common;
using Scheduler.Api.Data;

namespace Scheduler.IntegrationTests;

/// <summary>Successful bookings, how resources are chosen, and conflicts (409).</summary>
public class BookAppointmentTests : ApiTestBase
{
    public BookAppointmentTests(SchedulerApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task BookAppointment_WhenRequestIsValid_ReturnsCreatedAndSavesAppointment()
    {
        HttpResponseMessage response = await BookAsync(
            3, SeedData.PeriodicMaintenanceId, SeedData.DowntownDealershipId, At("09:00"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<AppointmentResponse>())!;
        Assert.Equal($"{AppointmentsUrl}/{body.Id}", response.Headers.Location?.ToString());

        Appointment saved = Assert.Single(await LoadAppointmentsAsync());
        Assert.Equal(2, saved.CustomerId); // owner of vehicle 3
        Assert.Equal(3, saved.VehicleId);
        Assert.Equal(SeedData.PeriodicMaintenanceId, saved.ServiceTypeId);
        Assert.Equal(SeedData.DowntownDealershipId, saved.DealershipId);
        Assert.Equal(1, saved.TechnicianId); // An and Binh are qualified and free, An has the smaller id
        Assert.Equal(1, saved.ServiceBayId); // smallest free bay
        // 09:00 to 10:00 local, stored in UTC
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 2, 0, 0, TimeSpan.Zero), saved.StartTime);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 3, 0, 0, TimeSpan.Zero), saved.EndTime);
        Assert.Equal(Appointment.StatusConfirmed, saved.Status);
        Assert.Equal(AppointmentResponse.From(saved), body);
    }

    [Fact]
    public async Task GetAppointment_WhenItExists_ReturnsTheBookedAppointment()
    {
        AppointmentResponse booked = await BookSuccessfullyAsync(
            1, SeedData.OilChangeId, SeedData.DowntownDealershipId, At("09:00"));

        var found = await Client.GetFromJsonAsync<AppointmentResponse>($"{AppointmentsUrl}/{booked.Id}");

        Assert.Equal(booked, found);
    }

    [Fact]
    public async Task BookAppointment_WhenTechnicianAlreadyHasBookingThatDay_ChoosesTheLessBusyOne()
    {
        AppointmentResponse first = await BookSuccessfullyAsync(
            1, SeedData.OilChangeId, SeedData.DowntownDealershipId, At("09:00"));
        AppointmentResponse second = await BookSuccessfullyAsync(
            2, SeedData.OilChangeId, SeedData.DowntownDealershipId, At("14:00"));

        // Technician 1 is free again at 14:00 but already has one booking that day
        Assert.Equal(1, first.TechnicianId);
        Assert.Equal(2, second.TechnicianId);
        Assert.Equal(1, second.ServiceBayId);
    }

    [Fact]
    public async Task BookAppointment_WhenItEndsExactlyAtClosingTime_Succeeds()
    {
        AppointmentResponse booked = await BookSuccessfullyAsync(
            1, SeedData.PeriodicMaintenanceId, SeedData.DowntownDealershipId, At("16:00"));

        // 17:00 local is 10:00 UTC
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero), booked.EndTime);
    }

    [Fact]
    public async Task BookAppointment_WhenSlotsAreAdjacentInTheOnlyBay_BothSucceed()
    {
        // Intervals are half-open: 10:00-10:30 and 10:30-11:00 do not overlap
        AppointmentResponse first = await BookSuccessfullyAsync(
            1, SeedData.OilChangeId, SeedData.RiversideDealershipId, At("10:00"));
        AppointmentResponse second = await BookSuccessfullyAsync(
            2, SeedData.OilChangeId, SeedData.RiversideDealershipId, At("10:30"));

        Assert.Equal(first.ServiceBayId, second.ServiceBayId);
        Assert.Equal(first.EndTime, second.StartTime);
    }

    [Fact]
    public async Task BookAppointment_WhenAllBaysAreTaken_ReturnsNoAvailability()
    {
        // Riverside has 2 technicians for oil changes but only 1 bay
        await BookSuccessfullyAsync(1, SeedData.OilChangeId, SeedData.RiversideDealershipId, At("10:00"));

        HttpResponseMessage response = await BookAsync(
            2, SeedData.OilChangeId, SeedData.RiversideDealershipId, At("10:00"));

        await AssertErrorAsync(response, HttpStatusCode.Conflict, ApiErrors.NoAvailability);
        Assert.Single(await LoadAppointmentsAsync());
    }

    [Fact]
    public async Task BookAppointment_WhenAllQualifiedTechniciansAreBusy_ReturnsNoAvailability()
    {
        // Downtown has 3 bays but only 1 active technician for engine diagnostics
        await BookSuccessfullyAsync(1, SeedData.EngineDiagnosticsId, SeedData.DowntownDealershipId, At("09:00"));

        HttpResponseMessage response = await BookAsync(
            2, SeedData.EngineDiagnosticsId, SeedData.DowntownDealershipId, At("10:00"));

        await AssertErrorAsync(response, HttpStatusCode.Conflict, ApiErrors.NoAvailability);
    }

    [Theory]
    [InlineData(SeedData.DowntownDealershipId)]
    [InlineData(SeedData.RiversideDealershipId)]
    public async Task BookAppointment_WhenVehicleHasOverlappingBooking_ReturnsVehicleAlreadyBooked(int secondDealershipId)
    {
        // 09:00-10:00 is booked, then 09:30 is requested at the same or at another dealership
        await BookSuccessfullyAsync(1, SeedData.PeriodicMaintenanceId, SeedData.DowntownDealershipId, At("09:00"));

        HttpResponseMessage response = await BookAsync(1, SeedData.OilChangeId, secondDealershipId, At("09:30"));

        await AssertErrorAsync(response, HttpStatusCode.Conflict, ApiErrors.VehicleAlreadyBooked);
    }

    [Fact]
    public async Task BookAppointment_WhenExclusionConstraintIsViolated_ReturnsServerErrorAndSavesNothing()
    {
        // Technician 1 belongs to Downtown. A row that links them to Riverside is invisible to the availability check,
        // so only the exclusion constraint can stop the double booking.
        await AddToDatabaseAsync(new Appointment
        {
            CustomerId = 3,
            VehicleId = 4,
            ServiceTypeId = SeedData.OilChangeId,
            DealershipId = SeedData.RiversideDealershipId,
            TechnicianId = 1,
            ServiceBayId = 4,
            StartTime = new DateTimeOffset(2026, 12, 21, 2, 0, 0, TimeSpan.Zero),
            EndTime = new DateTimeOffset(2026, 12, 21, 2, 30, 0, TimeSpan.Zero),
            Status = Appointment.StatusConfirmed,
            CreatedAt = new DateTimeOffset(2026, 12, 18, 1, 0, 0, TimeSpan.Zero),
        });

        HttpResponseMessage response = await BookAsync(
            1, SeedData.OilChangeId, SeedData.DowntownDealershipId, At("09:00"));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.NotEmpty(GetCorrelationId(response));
        Assert.Single(await LoadAppointmentsAsync());
    }
}
