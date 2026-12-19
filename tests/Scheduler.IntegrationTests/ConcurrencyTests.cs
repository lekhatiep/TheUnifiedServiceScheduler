using System.Net;
using Scheduler.Api.Common;
using Scheduler.Api.Data;

namespace Scheduler.IntegrationTests;

/// <summary>Many requests for the same slot at the same time: no double booking, no free capacity left unused.</summary>
[Trait("Category", "Concurrency")]
public class ConcurrencyTests : ApiTestBase
{
    private const int RequestCount = 100;

    public ConcurrencyTests(SchedulerApiFactory factory)
        : base(factory)
    {
    }

    [Theory]
    // 2 qualified technicians, 3 bays: technicians are the limit
    [InlineData(SeedData.DowntownDealershipId, SeedData.PeriodicMaintenanceId, 2)]
    // 2 qualified technicians, 1 bay: the bay is the limit
    [InlineData(SeedData.RiversideDealershipId, SeedData.OilChangeId, 1)]
    public async Task BookAppointment_When100VehiclesWantTheSameSlot_BooksExactlyTheFreeCapacity(
        int dealershipId, int serviceTypeId, int expectedBookings)
    {
        // One vehicle per request, otherwise the vehicle rule would reject requests before technicians and bays matter
        Vehicle[] vehicles = await CreateVehiclesAsync(RequestCount);

        var requests = new List<Task<HttpResponseMessage>>();
        foreach (Vehicle vehicle in vehicles)
        {
            requests.Add(BookAsync(vehicle.Id, serviceTypeId, dealershipId, At("09:00")));
        }

        HttpResponseMessage[] responses = await Task.WhenAll(requests);

        await AssertBookingsAsync(responses, expectedBookings, ApiErrors.NoAvailability);
    }

    [Fact]
    public async Task BookAppointment_WhenOneVehicleIsBookedAtTwoDealershipsAtOnce_BooksItOnce()
    {
        // The dealership lock does not help here, only the vehicle lock does
        var requests = new List<Task<HttpResponseMessage>>();
        for (int i = 0; i < RequestCount; i++)
        {
            int dealershipId = i % 2 == 0 ? SeedData.DowntownDealershipId : SeedData.RiversideDealershipId;
            requests.Add(BookAsync(1, SeedData.OilChangeId, dealershipId, At("09:00")));
        }

        HttpResponseMessage[] responses = await Task.WhenAll(requests);

        await AssertBookingsAsync(responses, 1, ApiErrors.VehicleAlreadyBooked);
    }

    private async Task AssertBookingsAsync(HttpResponseMessage[] responses, int expectedBookings, string expectedRejection)
    {
        List<Appointment> appointments = await LoadAppointmentsAsync();

        // One message with every number, so a failure shows the whole outcome and not only the first wrong value
        string expected = Describe(expectedBookings, RequestCount - expectedBookings, 0, expectedBookings, 0);
        string actual = Describe(
            responses.Count(r => r.StatusCode == HttpStatusCode.Created),
            responses.Count(r => r.StatusCode == HttpStatusCode.Conflict),
            responses.Count(r => r.StatusCode == HttpStatusCode.InternalServerError),
            appointments.Count,
            CountOverlaps(appointments));
        Assert.Equal(expected, actual);

        foreach (HttpResponseMessage response in responses)
        {
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                await AssertErrorAsync(response, HttpStatusCode.Conflict, expectedRejection);
            }
        }
    }

    private static string Describe(int created, int conflicts, int serverErrors, int savedAppointments, int overlaps)
    {
        return $"201={created} 409={conflicts} 500={serverErrors} saved={savedAppointments} overlaps={overlaps}";
    }

    // Pairs of appointments that overlap in time and share a technician, a bay or a vehicle
    private static int CountOverlaps(List<Appointment> appointments)
    {
        int overlaps = 0;
        for (int i = 0; i < appointments.Count; i++)
        {
            for (int j = i + 1; j < appointments.Count; j++)
            {
                Appointment first = appointments[i];
                Appointment second = appointments[j];

                bool isSameResource = first.TechnicianId == second.TechnicianId
                    || first.ServiceBayId == second.ServiceBayId
                    || first.VehicleId == second.VehicleId;
                bool isSameTime = first.StartTime < second.EndTime && second.StartTime < first.EndTime;
                if (isSameResource && isSameTime)
                {
                    overlaps++;
                }
            }
        }

        return overlaps;
    }

    private async Task<Vehicle[]> CreateVehiclesAsync(int count)
    {
        var vehicles = new Vehicle[count];
        for (int i = 0; i < count; i++)
        {
            vehicles[i] = new Vehicle
            {
                CustomerId = 1,
                BrandModel = "Test vehicle",
                LicensePlate = $"{SchedulerApiFactory.TestLicensePlatePrefix}{i}",
            };
        }

        await AddToDatabaseAsync(vehicles);
        return vehicles;
    }
}
