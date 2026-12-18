using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scheduler.Api.Appointments;
using Scheduler.Api.Data;

namespace Scheduler.IntegrationTests;

/// <summary>All API tests share one API and one database, so they run one after another.</summary>
[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<SchedulerApiFactory>
{
    public const string Name = "Api";
}

/// <summary>Starts every test without appointments and holds the helpers shared by the API tests.</summary>
[Collection(ApiCollection.Name)]
public abstract class ApiTestBase : IAsyncLifetime
{
    protected const string AppointmentsUrl = "/api/appointments";
    protected const string CorrelationIdHeader = "X-Correlation-Id";

    protected const int UnknownId = 999999;

    private readonly SchedulerApiFactory _factory;

    protected ApiTestBase(SchedulerApiFactory factory)
    {
        _factory = factory;
        Client = factory.CreateClient();
    }

    protected HttpClient Client { get; }

    public async Task InitializeAsync()
    {
        await _factory.ResetDataAsync();
    }

    public Task DisposeAsync()
    {
        Client.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>A time on the booking day used by the tests, in local time (UTC+7).</summary>
    protected static string At(string localTime)
    {
        return $"2026-12-21T{localTime}:00+07:00";
    }

    protected Task<HttpResponseMessage> BookAsync(int vehicleId, int serviceTypeId, int dealershipId, string startTime)
    {
        return Client.PostAsJsonAsync(AppointmentsUrl, new { vehicleId, serviceTypeId, dealershipId, startTime });
    }

    protected async Task<AppointmentResponse> BookSuccessfullyAsync(
        int vehicleId, int serviceTypeId, int dealershipId, string startTime)
    {
        HttpResponseMessage response = await BookAsync(vehicleId, serviceTypeId, dealershipId, startTime);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AppointmentResponse>())!;
    }

    protected static async Task AssertErrorAsync(
        HttpResponseMessage response, HttpStatusCode expectedStatus, string expectedCode)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expectedCode, problem.GetProperty("code").GetString());
        Assert.Equal(GetCorrelationId(response), problem.GetProperty("correlationId").GetString());
    }

    protected static string GetCorrelationId(HttpResponseMessage response)
    {
        return Assert.Single(response.Headers.GetValues(CorrelationIdHeader));
    }

    protected async Task<List<Appointment>> LoadAppointmentsAsync()
    {
        await using AsyncServiceScope scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
        return await dbContext.Appointments.AsNoTracking().ToListAsync();
    }

    protected async Task AddToDatabaseAsync<TEntity>(params TEntity[] entities)
        where TEntity : class
    {
        await using AsyncServiceScope scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
        dbContext.Set<TEntity>().AddRange(entities);
        await dbContext.SaveChangesAsync();
    }
}
