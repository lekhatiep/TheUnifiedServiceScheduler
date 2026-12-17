namespace Scheduler.Api.Data;

public class ServiceType
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public int DurationMinutes { get; set; }
}
