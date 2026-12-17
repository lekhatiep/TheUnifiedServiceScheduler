namespace Scheduler.Api.Data;

public class ServiceBay
{
    public int Id { get; set; }
    public int DealershipId { get; set; }
    public required string Name { get; set; }
}
