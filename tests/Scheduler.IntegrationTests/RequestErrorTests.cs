using System.Net;
using System.Text;
using Scheduler.Api.Common;
using Scheduler.Api.Data;

namespace Scheduler.IntegrationTests;

/// <summary>Rejected requests (400, 404, 422) and the order in which the checks run.</summary>
public class RequestErrorTests : ApiTestBase
{
    public RequestErrorTests(SchedulerApiFactory factory)
        : base(factory)
    {
    }

    [Theory]
    [InlineData("""{"vehicleId":""")] // malformed JSON
    [InlineData("""{"vehicleId":"abc","serviceTypeId":1,"dealershipId":1,"startTime":"2026-12-21T09:00:00+07:00"}""")] // id is not a number
    [InlineData("""{"serviceTypeId":1,"dealershipId":1,"startTime":"2026-12-21T09:00:00+07:00"}""")] // no vehicleId
    [InlineData("""{"vehicleId":1,"dealershipId":1,"startTime":"2026-12-21T09:00:00+07:00"}""")] // no serviceTypeId
    [InlineData("""{"vehicleId":1,"serviceTypeId":1,"startTime":"2026-12-21T09:00:00+07:00"}""")] // no dealershipId
    [InlineData("""{"vehicleId":1,"serviceTypeId":1,"dealershipId":1}""")] // no startTime
    [InlineData("""{"vehicleId":1,"serviceTypeId":1,"dealershipId":1,"startTime":"2026-12-21T09:00:00"}""")] // no offset
    public async Task BookAppointment_WhenRequestCannotBeRead_ReturnsInvalidRequest(string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        HttpResponseMessage response = await Client.PostAsync(AppointmentsUrl, content);

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, ApiErrors.InvalidRequest);
    }

    [Theory]
    [InlineData(UnknownId, 1, 1, ApiErrors.VehicleNotFound)]
    [InlineData(0, 1, 1, ApiErrors.VehicleNotFound)] // 0 is readable, so 404 like any unknown id (deliberate)
    [InlineData(1, UnknownId, 1, ApiErrors.ServiceTypeNotFound)]
    [InlineData(1, 1, UnknownId, ApiErrors.DealershipNotFound)]
    public async Task BookAppointment_WhenReferencedIdDoesNotExist_ReturnsNotFound(
        int vehicleId, int serviceTypeId, int dealershipId, string expectedCode)
    {
        HttpResponseMessage response = await BookAsync(vehicleId, serviceTypeId, dealershipId, At("09:00"));

        await AssertErrorAsync(response, HttpStatusCode.NotFound, expectedCode);
    }

    [Fact]
    public async Task GetAppointment_WhenItDoesNotExist_ReturnsAppointmentNotFound()
    {
        HttpResponseMessage response = await Client.GetAsync($"{AppointmentsUrl}/{UnknownId}");

        await AssertErrorAsync(response, HttpStatusCode.NotFound, ApiErrors.AppointmentNotFound);
    }

    [Theory]
    [InlineData("2026-12-21T09:15:00+07:00", ApiErrors.InvalidStartTime)]
    [InlineData("2027-03-01T09:00:00+07:00", ApiErrors.OutsideBookingWindow)] // more than 30 days after the fixed now
    [InlineData("2026-12-21T16:30:00+07:00", ApiErrors.OutsideBusinessHours)] // would end at 17:30
    public async Task BookAppointment_WhenTimeRuleIsBroken_ReturnsUnprocessableEntity(string startTime, string expectedCode)
    {
        HttpResponseMessage response = await BookAsync(
            1, SeedData.PeriodicMaintenanceId, SeedData.DowntownDealershipId, startTime);

        await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, expectedCode);
    }

    [Fact]
    public async Task BookAppointment_WhenDealershipHasNoQualifiedTechnician_ReturnsServiceNotOffered()
    {
        // Riverside technicians only do oil changes and periodic maintenance
        HttpResponseMessage response = await BookAsync(
            1, SeedData.BrakeServiceId, SeedData.RiversideDealershipId, At("09:00"));

        await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, ApiErrors.ServiceNotOffered);
    }

    // ---------- order of the checks: 400, 404, 422, 409 ----------

    [Fact]
    public async Task BookAppointment_WhenStartTimeIsUnreadableAndVehicleIsUnknown_ReturnsInvalidRequestFirst()
    {
        HttpResponseMessage response = await BookAsync(
            UnknownId, SeedData.OilChangeId, SeedData.DowntownDealershipId, "not a date");

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, ApiErrors.InvalidRequest);
    }

    [Fact]
    public async Task BookAppointment_WhenVehicleIsUnknownAndTimeRuleIsBroken_ReturnsNotFoundFirst()
    {
        HttpResponseMessage response = await BookAsync(
            UnknownId, SeedData.OilChangeId, SeedData.DowntownDealershipId, At("09:15"));

        await AssertErrorAsync(response, HttpStatusCode.NotFound, ApiErrors.VehicleNotFound);
    }

    [Fact]
    public async Task BookAppointment_WhenTimeRuleIsBrokenAndVehicleIsBooked_ReturnsUnprocessableEntityFirst()
    {
        await BookSuccessfullyAsync(1, SeedData.PeriodicMaintenanceId, SeedData.DowntownDealershipId, At("09:00"));

        HttpResponseMessage response = await BookAsync(
            1, SeedData.OilChangeId, SeedData.DowntownDealershipId, At("09:15"));

        await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, ApiErrors.InvalidStartTime);
    }
}
