using System.Net;

namespace Scheduler.IntegrationTests;

/// <summary>Health check, OpenAPI document and correlation id.</summary>
public class PlatformTests : ApiTestBase
{
    public PlatformTests(SchedulerApiFactory factory)
        : base(factory)
    {
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/swagger/v1/swagger.json")]
    public async Task Get_WhenApiIsRunning_ReturnsOk(string url)
    {
        HttpResponseMessage response = await Client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CorrelationId_WhenClientSendsSafeId_IsReturned()
    {
        HttpResponseMessage response = await SendWithCorrelationIdAsync("client-id_123");

        Assert.Equal("client-id_123", GetCorrelationId(response));
    }

    [Fact]
    public async Task CorrelationId_WhenClientSendsUnsafeId_IsReplaced()
    {
        HttpResponseMessage response = await SendWithCorrelationIdAsync("bad id {with} symbols");

        Assert.True(Guid.TryParse(GetCorrelationId(response), out _));
    }

    private async Task<HttpResponseMessage> SendWithCorrelationIdAsync(string correlationId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add(CorrelationIdHeader, correlationId);
        return await Client.SendAsync(request);
    }
}
